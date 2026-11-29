using System.Security.Claims;

namespace EasyFrete.Api.Endpoints.Helpers;

internal static class HttpContextUserExtensions
{
    public static (Guid UserId, string Role) GetCallerIdentity(this HttpContext http)
    {
        var idClaim = http.User.FindFirstValue(ClaimTypes.NameIdentifier);
        Guid.TryParse(idClaim, out var userId);
        var role = http.User.FindFirstValue(ClaimTypes.Role) ?? string.Empty;
        return (userId, role);
    }
}
