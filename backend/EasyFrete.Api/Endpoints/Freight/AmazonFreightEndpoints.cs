using EasyFrete.Api.Configuration;
using EasyFrete.Api.DTOs.Common;
using EasyFrete.Api.DTOs.Freight;
using EasyFrete.Api.Endpoints.Filters;
using EasyFrete.Api.Services.Freight;

namespace EasyFrete.Api.Endpoints.Freight;

public static class AmazonFreightEndpoints
{
    public static void MapAmazonFreightEndpoints(this RouteGroupBuilder api, ApiSettings settings)
    {
        api.MapPost("/frete/amazon/calcular", CalculateAmazonFreight)
            .AddEndpointFilter(ApiKeyEndpointFilter.JwtOrApiKeyFilter(settings.ExternalCalcApiKey))
            .RequireRateLimiting(RateLimitingConfiguration.ApiPolicy);
    }

    private static async Task<IResult> CalculateAmazonFreight(
        CalculateAmazonFreightRequest request,
        IAmazonFreightService service,
        CancellationToken ct)
    {
        var result = await service.CalculateAsync(request, ct);

        if (result.Success)
        {
            return TypedResults.Ok(result.Data);
        }

        return TypedResults.Json(
            new ErrorResponse(result.Error ?? "Erro ao calcular frete."),
            statusCode: result.StatusCode);
    }
}
