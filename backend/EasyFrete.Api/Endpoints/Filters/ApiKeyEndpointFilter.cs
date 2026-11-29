using System.Security.Cryptography;
using System.Text;
using EasyFrete.Api.DTOs.Common;
using EasyFrete.Api.Models.Constants;

namespace EasyFrete.Api.Endpoints.Filters;

internal static class ApiKeyEndpointFilter
{
    public static Func<EndpointFilterInvocationContext, EndpointFilterDelegate, ValueTask<object?>> JwtOrApiKeyFilter(
        string expectedKey) =>
        async (ctx, next) =>
        {
            var http = ctx.HttpContext;
            if (http.User.Identity?.IsAuthenticated == true || ApiKeyAuthenticator.IsValid(http, expectedKey))
            {
                return await next(ctx);
            }

            return ApiKeyAuthenticator.Unauthorized(
                "Não autorizado. Envie um JWT Bearer válido ou o header X-Api-Key.");
        };
}

internal static class ApiKeyAuthenticator
{
    public static bool IsValid(HttpContext http, string expectedKey)
    {
        if (string.IsNullOrEmpty(expectedKey)) return false;
        if (!http.Request.Headers.TryGetValue(AuthConstants.ApiKeyHeaderName, out var values)) return false;
        var provided = values.FirstOrDefault();
        return !string.IsNullOrEmpty(provided) && SecureEquals(provided.Trim(), expectedKey);
    }

    public static bool SecureEquals(string a, string b)
    {
        var bytesA = Encoding.UTF8.GetBytes(a);
        var bytesB = Encoding.UTF8.GetBytes(b);
        return CryptographicOperations.FixedTimeEquals(bytesA, bytesB);
    }

    public static IResult Unauthorized(string message) =>
        TypedResults.Json(new ErrorResponse(message), statusCode: StatusCodes.Status401Unauthorized);
}
