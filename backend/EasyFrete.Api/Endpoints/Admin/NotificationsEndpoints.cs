using EasyFrete.Api.Configuration;
using EasyFrete.Api.Data;
using EasyFrete.Api.DTOs.Admin;
using EasyFrete.Api.DTOs.Common;
using EasyFrete.Api.Endpoints.Helpers;
using EasyFrete.Api.Models.Constants;
using Microsoft.EntityFrameworkCore;

namespace EasyFrete.Api.Endpoints.Admin;

public static class NotificationsEndpoints
{
    public static void MapNotificationsEndpoints(this RouteGroupBuilder api)
    {
        api.MapGet("/admin/notificacoes", ListNotifications)
            .RequireAuthorization(p => p.RequireRole(UserRoles.Master, UserRoles.Admin))
            .RequireRateLimiting(RateLimitingConfiguration.ApiPolicy);

        api.MapPatch("/admin/notificacoes/{id:guid}/lida", MarkNotificationAsRead)
            .RequireAuthorization(p => p.RequireRole(UserRoles.Master, UserRoles.Admin))
            .RequireRateLimiting(RateLimitingConfiguration.ApiPolicy);

        api.MapPost("/admin/notificacoes/marcar-todas-lidas", MarkAllNotificationsAsRead)
            .RequireAuthorization(p => p.RequireRole(UserRoles.Master, UserRoles.Admin))
            .RequireRateLimiting(RateLimitingConfiguration.ApiPolicy);
    }

    private static async Task<IResult> ListNotifications(
        HttpContext http,
        AppDbContext db,
        CancellationToken ct)
    {
        var (selfId, _) = http.GetCallerIdentity();

        var unreadCount = await db.Notifications
            .AsNoTracking()
            .CountAsync(n => n.RecipientId == selfId && !n.IsRead, ct);

        var items = await db.Notifications
            .AsNoTracking()
            .Where(n => n.RecipientId == selfId)
            .OrderByDescending(n => n.CreatedAt)
            .Take(AdminLimits.MaxNotificationsReturned)
            .Select(n => new NotificationItemResponse(
                n.Id,
                n.Type,
                n.Title,
                n.Message,
                n.ReferenceId,
                n.IsRead,
                DateTime.SpecifyKind(n.CreatedAt, DateTimeKind.Utc),
                n.ReadAt.HasValue ? DateTime.SpecifyKind(n.ReadAt.Value, DateTimeKind.Utc) : null))
            .ToListAsync(ct);

        return TypedResults.Ok(new NotificationsResponse(unreadCount, items));
    }

    private static async Task<IResult> MarkNotificationAsRead(
        Guid id,
        HttpContext http,
        AppDbContext db,
        TimeProvider clock,
        CancellationToken ct)
    {
        var (selfId, _) = http.GetCallerIdentity();

        var notification = await db.Notifications
            .FirstOrDefaultAsync(n => n.Id == id && n.RecipientId == selfId, ct);
        if (notification is null)
            return TypedResults.NotFound(new ErrorResponse("Notificação não encontrada."));

        if (!notification.IsRead)
        {
            notification.IsRead = true;
            notification.ReadAt = clock.GetUtcNow().UtcDateTime;
            await db.SaveChangesAsync(ct);
        }

        return TypedResults.Ok(new MessageResponse("Notificação marcada como lida."));
    }

    private static async Task<IResult> MarkAllNotificationsAsRead(
        HttpContext http,
        AppDbContext db,
        TimeProvider clock,
        CancellationToken ct)
    {
        var (selfId, _) = http.GetCallerIdentity();
        var now = clock.GetUtcNow().UtcDateTime;

        var unreadNotifications = await db.Notifications
            .Where(n => n.RecipientId == selfId && !n.IsRead)
            .ToListAsync(ct);

        foreach (var notification in unreadNotifications)
        {
            notification.IsRead = true;
            notification.ReadAt = now;
        }

        if (unreadNotifications.Count > 0)
            await db.SaveChangesAsync(ct);

        return TypedResults.Ok(new MessageResponse("Todas as notificações foram marcadas como lidas."));
    }
}
