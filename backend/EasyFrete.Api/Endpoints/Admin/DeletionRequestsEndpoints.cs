using EasyFrete.Api.Configuration;
using EasyFrete.Api.Data;
using EasyFrete.Api.DTOs.Admin;
using EasyFrete.Api.DTOs.Common;
using EasyFrete.Api.Endpoints.Helpers;
using EasyFrete.Api.Models.Constants;
using EasyFrete.Api.Models.Entities;
using EasyFrete.Api.Services.Admin;
using Microsoft.EntityFrameworkCore;

namespace EasyFrete.Api.Endpoints.Admin;

public static class DeletionRequestsEndpoints
{
    public static void MapDeletionRequestsEndpoints(this RouteGroupBuilder api)
    {
        // Deletion requests (Admin requests -> Master approves or rejects)
        api.MapGet("/admin/exclusoes", ListDeletionRequests)
            .RequireAuthorization(p => p.RequireRole(UserRoles.Master, UserRoles.Admin))
            .RequireRateLimiting(RateLimitingConfiguration.ApiPolicy);

        api.MapPost("/admin/exclusoes", CreateDeletionRequest)
            .RequireAuthorization(p => p.RequireRole(UserRoles.Admin))
            .RequireRateLimiting(RateLimitingConfiguration.ApiPolicy);

        api.MapPost("/admin/exclusoes/{id:guid}/aprovar", ApproveDeletionRequest)
            .RequireAuthorization(p => p.RequireRole(UserRoles.Master))
            .RequireRateLimiting(RateLimitingConfiguration.ApiPolicy);

        api.MapPost("/admin/exclusoes/{id:guid}/recusar", RejectDeletionRequest)
            .RequireAuthorization(p => p.RequireRole(UserRoles.Master))
            .RequireRateLimiting(RateLimitingConfiguration.ApiPolicy);
    }

    private static async Task<IResult> ListDeletionRequests(
        string? status,
        HttpContext http,
        AppDbContext db,
        CancellationToken ct)
    {
        var (selfId, selfRole) = http.GetCallerIdentity();
        var query = db.DeletionRequests.AsNoTracking();

        if (selfRole != UserRoles.Master)
        {
            query = query.Where(s => s.RequestedById == selfId);
        }

        if (!string.IsNullOrWhiteSpace(status))
        {
            query = query.Where(s => s.Status == status.Trim());
        }

        var items = await query
            .OrderBy(s => s.Status == DeletionRequestStatuses.Pending ? 0 : 1)
            .ThenByDescending(s => s.CreatedAt)
            .Select(s => ToDeletionRequestResponse(s))
            .ToListAsync(ct);

        return TypedResults.Ok(items);
    }

    private static async Task<IResult> CreateDeletionRequest(
        CreateDeletionRequest? request,
        HttpContext http,
        AppDbContext db,
        ApiSettings settings,
        TimeProvider clock,
        CancellationToken ct)
    {
        if (request is null || request.TargetUserId == Guid.Empty)
            return TypedResults.BadRequest(new ErrorResponse("Informe o usuário para solicitar exclusão."));

        var reason = request.Reason?.Trim() ?? string.Empty;
        if (reason.Length < AdminLimits.MinReasonLength)
            return TypedResults.BadRequest(new ErrorResponse($"Informe um motivo com pelo menos {AdminLimits.MinReasonLength} caracteres."));
        if (reason.Length > AdminLimits.MaxReasonLength)
            return TypedResults.BadRequest(new ErrorResponse($"O motivo excede o máximo de {AdminLimits.MaxReasonLength} caracteres."));

        var (selfId, _) = http.GetCallerIdentity();
        if (selfId == request.TargetUserId)
            return TypedResults.BadRequest(new ErrorResponse("Não é permitido solicitar a exclusão da própria conta."));

        var targetUser = await db.Users.AsNoTracking()
            .FirstOrDefaultAsync(u => u.Id == request.TargetUserId, ct);
        if (targetUser is null)
            return TypedResults.NotFound(new ErrorResponse("Usuário não encontrado."));

        if (targetUser.Role == UserRoles.Master ||
            targetUser.Email == settings.NormalizedAdminEmail ||
            targetUser.Role == UserRoles.Admin)
        {
            return TypedResults.Json(
                new ErrorResponse("Administradores comuns podem solicitar exclusão apenas de contas com perfil Usuário."),
                statusCode: StatusCodes.Status403Forbidden);
        }

        var alreadyPending = await db.DeletionRequests.AnyAsync(
            s => s.TargetUserId == targetUser.Id && s.Status == DeletionRequestStatuses.Pending, ct);
        if (alreadyPending)
        {
            return TypedResults.Conflict(new ErrorResponse("Já existe uma solicitação de exclusão pendente para este usuário."));
        }

        var requester = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == selfId, ct);
        var requesterName = requester?.Name ?? "Administrador";
        var now = clock.GetUtcNow().UtcDateTime;

        var deletionRequest = new DeletionRequest
        {
            TargetUserId = targetUser.Id,
            TargetUserName = targetUser.Name,
            TargetUserEmail = targetUser.Email,
            RequestedById = selfId,
            RequestedByName = requesterName,
            Reason = reason,
            Status = DeletionRequestStatuses.Pending,
            CreatedAt = now
        };

        db.DeletionRequests.Add(deletionRequest);

        var masterId = await db.Users
            .AsNoTracking()
            .Where(u => u.Role == UserRoles.Master && u.Status == UserStatuses.Approved)
            .Select(u => (Guid?)u.Id)
            .FirstOrDefaultAsync(ct);

        if (masterId.HasValue)
        {
            db.Notifications.Add(new Notification
            {
                RecipientId = masterId.Value,
                Type = NotificationTypes.DeletionRequest,
                Title = "Solicitação de exclusão",
                Message = $"{requesterName} solicitou a exclusão de {targetUser.Name} ({targetUser.Email}).",
                ReferenceId = deletionRequest.Id,
                IsRead = false,
                CreatedAt = now
            });
        }

        await db.SaveChangesAsync(ct);

        return TypedResults.Created(
            $"/api/v1/admin/exclusoes/{deletionRequest.Id}",
            ToDeletionRequestResponse(deletionRequest));
    }

    private static async Task<IResult> ApproveDeletionRequest(
        Guid id,
        DecideDeletionRequest? request,
        HttpContext http,
        AppDbContext db,
        ApiSettings settings,
        TimeProvider clock,
        CancellationToken ct)
    {
        var notes = string.IsNullOrWhiteSpace(request?.Notes) ? null : request.Notes.Trim();
        if (notes is not null && notes.Length > AdminLimits.MaxReasonLength)
            return TypedResults.BadRequest(new ErrorResponse($"A observação excede {AdminLimits.MaxReasonLength} caracteres."));

        var deletionRequest = await db.DeletionRequests.FirstOrDefaultAsync(s => s.Id == id, ct);
        if (deletionRequest is null)
            return TypedResults.NotFound(new ErrorResponse("Solicitação de exclusão não encontrada."));

        if (deletionRequest.Status != DeletionRequestStatuses.Pending)
            return TypedResults.Conflict(new ErrorResponse("Esta solicitação já foi decidida."));

        var (selfId, _) = http.GetCallerIdentity();
        var master = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == selfId, ct);
        var masterName = master?.Name ?? UserRoles.Master;
        var now = clock.GetUtcNow().UtcDateTime;

        await using var tx = await db.Database.BeginTransactionAsync(ct);

        if (deletionRequest.TargetUserId.HasValue)
        {
            var targetUser = await db.Users.FirstOrDefaultAsync(
                u => u.Id == deletionRequest.TargetUserId.Value, ct);
            if (targetUser is not null)
            {
                if (targetUser.Role == UserRoles.Master ||
                    targetUser.Email == settings.NormalizedAdminEmail ||
                    targetUser.Id == selfId)
                {
                    return TypedResults.BadRequest(new ErrorResponse("A conta Master não pode ser excluída."));
                }

                await AdminNotificationHelper.MarkRegistrationNotificationsAsReadAsync(db, targetUser.Id, now, ct);
                db.Users.Remove(targetUser);
            }
        }

        deletionRequest.TargetUserId = null;
        deletionRequest.Status = DeletionRequestStatuses.Approved;
        deletionRequest.DecidedById = selfId;
        deletionRequest.DecidedByName = masterName;
        deletionRequest.DecisionNotes = notes;
        deletionRequest.DecidedAt = now;

        await AdminNotificationHelper.MarkDeletionRequestNotificationsAsReadAsync(db, deletionRequest.Id, now, ct);
        await AdminNotificationHelper.NotifyAdminOnDeletionDecisionAsync(db, deletionRequest, approved: true, now, ct);

        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        return TypedResults.Ok(ToDeletionRequestResponse(deletionRequest));
    }

    private static async Task<IResult> RejectDeletionRequest(
        Guid id,
        DecideDeletionRequest? request,
        HttpContext http,
        AppDbContext db,
        TimeProvider clock,
        CancellationToken ct)
    {
        var notes = string.IsNullOrWhiteSpace(request?.Notes) ? null : request.Notes.Trim();
        if (notes is not null && notes.Length > AdminLimits.MaxReasonLength)
            return TypedResults.BadRequest(new ErrorResponse($"A observação excede {AdminLimits.MaxReasonLength} caracteres."));

        var deletionRequest = await db.DeletionRequests.FirstOrDefaultAsync(s => s.Id == id, ct);
        if (deletionRequest is null)
            return TypedResults.NotFound(new ErrorResponse("Solicitação de exclusão não encontrada."));

        if (deletionRequest.Status != DeletionRequestStatuses.Pending)
            return TypedResults.Conflict(new ErrorResponse("Esta solicitação já foi decidida."));

        var (selfId, _) = http.GetCallerIdentity();
        var master = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == selfId, ct);
        var masterName = master?.Name ?? UserRoles.Master;
        var now = clock.GetUtcNow().UtcDateTime;

        deletionRequest.Status = DeletionRequestStatuses.Rejected;
        deletionRequest.DecidedById = selfId;
        deletionRequest.DecidedByName = masterName;
        deletionRequest.DecisionNotes = notes;
        deletionRequest.DecidedAt = now;

        await AdminNotificationHelper.MarkDeletionRequestNotificationsAsReadAsync(db, deletionRequest.Id, now, ct);
        await AdminNotificationHelper.NotifyAdminOnDeletionDecisionAsync(db, deletionRequest, approved: false, now, ct);

        await db.SaveChangesAsync(ct);

        return TypedResults.Ok(ToDeletionRequestResponse(deletionRequest));
    }

    private static DeletionRequestResponse ToDeletionRequestResponse(DeletionRequest request) =>
        new(
            request.Id,
            request.TargetUserId,
            request.TargetUserName,
            request.TargetUserEmail,
            request.RequestedById,
            request.RequestedByName,
            request.Reason,
            request.Status,
            DateTime.SpecifyKind(request.CreatedAt, DateTimeKind.Utc),
            request.DecidedById,
            request.DecidedByName,
            request.DecisionNotes,
            request.DecidedAt.HasValue ? DateTime.SpecifyKind(request.DecidedAt.Value, DateTimeKind.Utc) : null);
}
