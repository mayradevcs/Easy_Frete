using EasyFrete.Api.Configuration;
using EasyFrete.Api.Data;
using EasyFrete.Api.DTOs.Common;
using EasyFrete.Api.DTOs.Products;
using Microsoft.EntityFrameworkCore;

namespace EasyFrete.Api.Endpoints.Products;

public static class ProductsEndpoints
{
    private const int DefaultPageSize = 100;

    public static void MapProductsEndpoints(this RouteGroupBuilder api)
    {
        api.MapGet("/produtos", ListProducts)
            .RequireAuthorization();

        api.MapGet("/produtos/{sku}", GetProductBySku)
            .RequireAuthorization()
            .RequireRateLimiting(RateLimitingConfiguration.ApiPolicy);
    }

    private static async Task<IResult> ListProducts(AppDbContext db, CancellationToken ct)
    {
        var items = await db.Products
            .AsNoTracking()
            .OrderByDescending(p => p.UpdatedAt)
            .Take(DefaultPageSize)
            .Select(p => new ProductResponse(
                p.Sku,
                p.Name,
                p.RealWeightKg,
                p.LengthCm,
                p.WidthCm,
                p.HeightCm,
                p.UpdatedAt,
                p.DriveLink))
            .ToListAsync(ct);

        return TypedResults.Ok(items);
    }

    private static async Task<IResult> GetProductBySku(string sku, AppDbContext db, CancellationToken ct)
    {
        var normalizedSku = sku.Trim();
        var product = await db.Products
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.Sku == normalizedSku, ct);

        if (product is null)
        {
            return TypedResults.NotFound(new ErrorResponse($"Produto '{normalizedSku}' não encontrado."));
        }

        return TypedResults.Ok(new ProductResponse(
            product.Sku,
            product.Name,
            product.RealWeightKg,
            product.LengthCm,
            product.WidthCm,
            product.HeightCm,
            product.UpdatedAt,
            product.DriveLink));
    }
}
