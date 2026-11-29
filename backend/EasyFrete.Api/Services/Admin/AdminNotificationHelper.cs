using EasyFrete.Api.Data;
using EasyFrete.Api.Models.Constants;
using EasyFrete.Api.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace EasyFrete.Api.Services.Admin;

internal static class AdminNotificationHelper
{
    public static async Task ResolvePendingDeletionRequestsForDeletedUserAsync(
        AppDbContext db,
        User targetUser,
        Guid masterId,
        string masterName,
        string? notes,
        DateTime utcNow,
        CancellationToken ct)
    {
        var pendingRequests = await db.DeletionRequests
            .Where(s => s.TargetUserId == targetUser.Id && s.Status == DeletionRequestStatuses.Pending)
            .ToListAsync(ct);

        foreach (var request in pendingRequests)
        {
            request.TargetUserId = null;
            request.Status = DeletionRequestStatuses.Approved;
            request.DecidedById = masterId;
            request.DecidedByName = masterName;
            request.DecisionNotes = notes;
            request.DecidedAt = utcNow;

            await MarkDeletionRequestNotificationsAsReadAsync(db, request.Id, utcNow, ct);
            await NotifyAdminOnDeletionDecisionAsync(db, request, approved: true, utcNow, ct);
        }

        // Unlink historical already-decided requests so the audit trail remains intact after user deletion.
        var historicalRequests = await db.DeletionRequests
            .Where(s => s.TargetUserId == targetUser.Id && s.Status != DeletionRequestStatuses.Pending)
            .ToListAsync(ct);
        foreach (var historical in historicalRequests)
        {
            historical.TargetUserId = null;
        }
    }

    public static async Task NotifyAdminOnDeletionDecisionAsync(
        AppDbContext db,
        DeletionRequest deletionRequest,
        bool approved,
        DateTime utcNow,
        CancellationToken ct)
    {
        if (!deletionRequest.RequestedById.HasValue)
            return;

        var requesterExists = await db.Users
            .AsNoTracking()
            .AnyAsync(u => u.Id == deletionRequest.RequestedById.Value && u.Status == UserStatuses.Approved, ct);
        if (!requesterExists)
            return;

        var notesSuffix = string.IsNullOrWhiteSpace(deletionRequest.DecisionNotes)
            ? string.Empty
            : $" Observação: \"{deletionRequest.DecisionNotes}\"";

        db.Notifications.Add(new Notification
        {
            RecipientId = deletionRequest.RequestedById.Value,
            Type = approved ? NotificationTypes.DeletionApproved : NotificationTypes.DeletionRejected,
            Title = approved ? "Exclusão aprovada pela Master" : "Exclusão recusada pela Master",
            Message = approved
                ? $"A conta de {deletionRequest.TargetUserName} ({deletionRequest.TargetUserEmail}) foi excluída conforme sua solicitação."
                : $"Sua solicitação para excluir {deletionRequest.TargetUserName} ({deletionRequest.TargetUserEmail}) foi recusada.{notesSuffix}",
            ReferenceId = deletionRequest.Id,
            IsRead = false,
            CreatedAt = utcNow
        });
    }

    public static Task MarkDeletionRequestNotificationsAsReadAsync(
        AppDbContext db,
        Guid deletionRequestId,
        DateTime utcNow,
        CancellationToken ct) =>
        MarkNotificationsByTypeAndReferenceAsReadAsync(
            db,
            NotificationTypes.DeletionRequest,
            deletionRequestId,
            utcNow,
            ct);

    public static Task MarkRegistrationNotificationsAsReadAsync(
        AppDbContext db,
        Guid userId,
        DateTime utcNow,
        CancellationToken ct) =>
        MarkNotificationsByTypeAndReferenceAsReadAsync(
            db,
            NotificationTypes.PendingRegistration,
            userId,
            utcNow,
            ct);

    private static async Task MarkNotificationsByTypeAndReferenceAsReadAsync(
        AppDbContext db,
        string type,
        Guid referenceId,
        DateTime utcNow,
        CancellationToken ct)
    {
        var notifications = await db.Notifications
            .Where(n => n.Type == type && n.ReferenceId == referenceId && !n.IsRead)
            .ToListAsync(ct);

        foreach (var notification in notifications)
        {
            notification.IsRead = true;
            notification.ReadAt = utcNow;
        }
    }
}
