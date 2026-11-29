using EasyFrete.Api.Configuration;
using EasyFrete.Api.DTOs.Common;
using EasyFrete.Api.Endpoints.Admin;
using EasyFrete.Api.Endpoints.Auth;
using EasyFrete.Api.Endpoints.Freight;
using EasyFrete.Api.Endpoints.Products;
using EasyFrete.Api.Endpoints.Tariffs;

namespace EasyFrete.Api.Endpoints;

public static class ApiEndpoints
{
    public static void MapApiEndpoints(this WebApplication app)
    {
        var settings = app.Services.GetRequiredService<ApiSettings>();
        var clock = app.Services.GetRequiredService<TimeProvider>();
        var api = app.MapGroup("/api/v1");

        api.MapGet("/health", () => TypedResults.Ok(new HealthResponse("Healthy", clock.GetUtcNow().UtcDateTime)))
            .AllowAnonymous();

        api.MapAuthSessionEndpoints(settings);
        api.MapPasswordResetEndpoints();

        api.MapAdminUsersEndpoints();
        api.MapDeletionRequestsEndpoints();
        api.MapNotificationsEndpoints();

        api.MapProductsEndpoints();
        api.MapProductSyncEndpoints(settings);

        api.MapMagaluFreightEndpoints(settings);
        api.MapAmazonFreightEndpoints(settings);

        api.MapMagaluTariffsEndpoints(settings);
        api.MapAmazonTariffsEndpoints(settings);

        // Explicit alias for /api/auth/logout while keeping /api/v1/auth/logout
        app.MapPost("/api/auth/logout", AuthSessionEndpoints.Logout)
            .AllowAnonymous();
    }
}
