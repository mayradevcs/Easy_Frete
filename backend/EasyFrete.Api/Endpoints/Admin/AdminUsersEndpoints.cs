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

public static class AdminUsersEndpoints
{
    public static void MapAdminUsersEndpoints(this RouteGroupBuilder api)
    {
        api.MapGet("/admin/usuarios", ListUsers)
            .RequireAuthorization(p => p.RequireRole(UserRoles.Master, UserRoles.Admin))
            .RequireRateLimiting(RateLimitingConfiguration.ApiPolicy);

        api.MapPatch("/admin/usuarios/{id:guid}", UpdateUser)
            .RequireAuthorization(p => p.RequireRole(UserRoles.Master, UserRoles.Admin))
            .RequireRateLimiting(RateLimitingConfiguration.ApiPolicy);

        api.MapDelete("/admin/usuarios/{id:guid}", DeleteUser)
            .RequireAuthorization(p => p.RequireRole(UserRoles.Master))
            .RequireRateLimiting(RateLimitingConfiguration.ApiPolicy);
    }

    private static async Task<IResult> ListUsers(
        string? status,
        string? role,
        string? q,
        AppDbContext db,
        CancellationToken ct)
    {
        var query = db.Users.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(status))
            query = query.Where(u => u.Status == status.Trim());

        if (!string.IsNullOrWhiteSpace(role))
            query = query.Where(u => u.Role == role.Trim());

        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = q.Trim().ToLowerInvariant();
            query = query.Where(u =>
                u.Name.ToLower().Contains(term) ||
                u.Email.ToLower().Contains(term));
        }

        var users = await query
            .OrderBy(u => u.Status == UserStatuses.Pending ? 0 : u.Role == UserRoles.Master ? 1 : u.Role == UserRoles.Admin ? 2 : 3)
            .ThenBy(u => u.Name)
            .ToListAsync(ct);

        var pendingDeletionUserIds = await db.DeletionRequests
            .AsNoTracking()
            .Where(s => s.Status == DeletionRequestStatuses.Pending && s.TargetUserId != null)
            .Select(s => s.TargetUserId!.Value)
            .ToHashSetAsync(ct);

        var result = users
            .Select(u => ToAdminUserResponse(u, pendingDeletionUserIds.Contains(u.Id)))
            .ToList();

        return TypedResults.Ok(result);
    }

    private static async Task<IResult> UpdateUser(
        Guid id,
        AdminUserPatchRequest? request,
        HttpContext http,
        AppDbContext db,
        ApiSettings settings,
        TimeProvider clock,
        CancellationToken ct)
    {
        if (request is null ||
            (request.Name is null &&
             request.Email is null &&
             string.IsNullOrWhiteSpace(request.Status) &&
             string.IsNullOrWhiteSpace(request.Role)))
        {
            return TypedResults.BadRequest(new ErrorResponse("Informe pelo menos um campo para atualizar."));
        }

        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == id, ct);
        if (user is null)
            return TypedResults.NotFound(new ErrorResponse("Usuário não encontrado."));

        var (selfId, selfRole) = http.GetCallerIdentity();
        var isSelf = selfId == id;
        var callerIsMaster = selfRole == UserRoles.Master;
        var targetIsMaster = user.Role == UserRoles.Master;
        var targetIsAdmin = user.Role == UserRoles.Admin;

        // Hierarchy rules:
        // 1) Master account: only the Master account itself can update its allowed Name (email, role, and status are always protected).
        if (targetIsMaster && !callerIsMaster)
        {
            return TypedResults.Json(
                new ErrorResponse("Apenas a conta Master pode visualizar ou alterar seus próprios dados permitidos."),
                statusCode: StatusCodes.Status403Forbidden);
        }

        // 2) Common Admins cannot modify another Admin or themselves via the admin panel.
        if (!callerIsMaster && targetIsAdmin)
        {
            return TypedResults.Json(
                new ErrorResponse("Administradores comuns podem gerenciar apenas contas de Usuário."),
                statusCode: StatusCodes.Status403Forbidden);
        }

        if (!string.IsNullOrWhiteSpace(request.Status))
        {
            if (request.Status is not (UserStatuses.Pending or UserStatuses.Approved or UserStatuses.Rejected))
                return TypedResults.BadRequest(new ErrorResponse("Status inválido."));
            if ((isSelf || targetIsMaster) && request.Status != UserStatuses.Approved)
                return TypedResults.BadRequest(new ErrorResponse("Não é permitido alterar o Status da conta Master ou da própria conta para fora de Aprovado."));
        }

        if (!string.IsNullOrWhiteSpace(request.Role))
        {
            if (request.Role == UserRoles.Master)
            {
                if (!targetIsMaster)
                    return TypedResults.BadRequest(new ErrorResponse("A Role Master é definida exclusivamente pela configuração do servidor."));
            }
            else if (request.Role is not (UserRoles.Admin or UserRoles.User))
            {
                return TypedResults.BadRequest(new ErrorResponse("Role inválida."));
            }

            if (targetIsMaster && request.Role != UserRoles.Master)
                return TypedResults.BadRequest(new ErrorResponse("Não é permitido alterar a Role da conta Master."));

            if (!callerIsMaster && request.Role != user.Role)
            {
                return TypedResults.Json(
                    new ErrorResponse("Apenas a conta Master pode alterar o perfil de acesso de um usuário."),
                    statusCode: StatusCodes.Status403Forbidden);
            }

            if (isSelf && !targetIsMaster && request.Role != selfRole)
                return TypedResults.BadRequest(new ErrorResponse("Não é permitido alterar sua própria Role."));
        }

        string? newEmail = null;
        if (request.Email is not null)
        {
            var email = request.Email.Trim().ToLowerInvariant();
            if (string.IsNullOrEmpty(email))
                return TypedResults.BadRequest(new ErrorResponse("E-mail não pode estar vazio."));
            if (email.Length > AuthConstants.MaxEmailLength)
                return TypedResults.BadRequest(new ErrorResponse($"E-mail excede {AuthConstants.MaxEmailLength} caracteres."));
            if (!AuthSecurityHelpers.IsValidEmail(email))
                return TypedResults.BadRequest(new ErrorResponse("Informe um e-mail válido."));

            if (email != user.Email)
            {
                if (targetIsMaster || user.Email == settings.NormalizedAdminEmail)
                {
                    return TypedResults.BadRequest(new ErrorResponse(
                        "O e-mail da conta Master é definido na configuração do servidor."));
                }
                if (await db.Users.AnyAsync(u => u.Id != id && u.Email == email, ct))
                    return TypedResults.Conflict(new ErrorResponse("Este e-mail já está cadastrado."));
                newEmail = email;
            }
        }

        if (request.Name is not null)
        {
            var name = request.Name.Trim();
            if (string.IsNullOrEmpty(name))
                return TypedResults.BadRequest(new ErrorResponse("Nome não pode estar vazio."));
            if (name.Length > AuthConstants.MaxNameLength)
                return TypedResults.BadRequest(new ErrorResponse($"Nome excede {AuthConstants.MaxNameLength} caracteres."));
            user.Name = name;
        }

        var previousStatus = user.Status;
        var previousRole = user.Role;
        var now = clock.GetUtcNow().UtcDateTime;

        if (newEmail is not null)
            user.Email = newEmail;
        if (!string.IsNullOrWhiteSpace(request.Status))
            user.Status = request.Status;
        if (!string.IsNullOrWhiteSpace(request.Role))
            user.Role = request.Role;

        // Rotate SecurityStamp when role changes or status leaves Approved to revoke active JWTs immediately.
        if (user.Role != previousRole ||
            (previousStatus == UserStatuses.Approved && user.Status != UserStatuses.Approved))
        {
            user.SecurityStamp = Guid.NewGuid().ToString("N");
        }

        if (previousStatus == UserStatuses.Approved && user.Status != UserStatuses.Approved)
        {
            var activeRefreshTokens = await db.RefreshTokens
                .Where(t => t.UserId == user.Id && t.RevokedAt == null)
                .ToListAsync(ct);

            foreach (var refreshToken in activeRefreshTokens)
            {
                refreshToken.RevokedAt = now;
            }
        }

        // Mark pending registration notifications as read when a pending user is approved or rejected.
        if (previousStatus == UserStatuses.Pending && user.Status != UserStatuses.Pending)
        {
            await AdminNotificationHelper.MarkRegistrationNotificationsAsReadAsync(db, user.Id, now, ct);
        }

        user.UpdatedAt = now;
        await db.SaveChangesAsync(ct);

        var hasPendingDeletion = await db.DeletionRequests
            .AnyAsync(s => s.TargetUserId == user.Id && s.Status == DeletionRequestStatuses.Pending, ct);

        return TypedResults.Ok(ToAdminUserResponse(user, hasPendingDeletion));
    }

    private static async Task<IResult> DeleteUser(
        Guid id,
        HttpContext http,
        AppDbContext db,
        ApiSettings settings,
        TimeProvider clock,
        CancellationToken ct)
    {
        var (selfId, _) = http.GetCallerIdentity();

        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == id, ct);
        if (user is null)
            return TypedResults.NotFound(new ErrorResponse("Usuário não encontrado."));

        if (selfId == id ||
            user.Role == UserRoles.Master ||
            user.Email == settings.NormalizedAdminEmail)
        {
            return TypedResults.BadRequest(new ErrorResponse("A conta Master não pode ser excluída."));
        }

        var master = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == selfId, ct);
        var masterName = master?.Name ?? UserRoles.Master;
        var now = clock.GetUtcNow().UtcDateTime;

        await using var tx = await db.Database.BeginTransactionAsync(ct);

        await AdminNotificationHelper.ResolvePendingDeletionRequestsForDeletedUserAsync(
            db, user, selfId, masterName, null, now, ct);

        await AdminNotificationHelper.MarkRegistrationNotificationsAsReadAsync(db, user.Id, now, ct);

        db.Users.Remove(user);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        return TypedResults.Ok(new MessageResponse($"Usuário '{user.Name}' excluído permanentemente."));
    }

    private static AdminUserResponse ToAdminUserResponse(User user, bool hasPendingDeletionRequest) =>
        new(
            user.Id,
            user.Name,
            user.Email,
            user.Role,
            user.Status,
            DateTime.SpecifyKind(user.CreatedAt, DateTimeKind.Utc),
            hasPendingDeletionRequest);
}
