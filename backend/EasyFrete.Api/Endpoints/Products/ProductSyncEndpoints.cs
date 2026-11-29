using EasyFrete.Api.Configuration;
using EasyFrete.Api.Data;
using EasyFrete.Api.DTOs.Common;
using EasyFrete.Api.DTOs.Products;
using EasyFrete.Api.Endpoints.Filters;
using EasyFrete.Api.Models.Constants;
using EasyFrete.Api.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace EasyFrete.Api.Endpoints.Products;

public static class ProductSyncEndpoints
{
    private const int MaxBatchSize = 5000;
    private const int ChunkSize = 500;
    private const int MaxSkuLength = 64;
    private const int MaxNameLength = 255;

    public static void MapProductSyncEndpoints(this RouteGroupBuilder api, ApiSettings settings)
    {
        api.MapPost("/produtos/sync-lote", SyncProductBatch)
            .AddEndpointFilter(ApiKeyEndpointFilter.JwtOrApiKeyFilter(settings.SyncApiKey))
            .RequireRateLimiting(RateLimitingConfiguration.SyncPolicy);
    }

    private static async Task<IResult> SyncProductBatch(
        ProductBatchSyncRequest? request,
        AppDbContext db,
        TimeProvider clock,
        CancellationToken ct)
    {
        var products = request?.Products;
        if (request is null || products is null || products.Count == 0)
        {
            return TypedResults.BadRequest(
                new ErrorResponse("Envie { origem, produtos: [...] } com ao menos um produto."));
        }

        if (products.Count > MaxBatchSize)
        {
            return TypedResults.BadRequest(
                new ErrorResponse($"Lote excede o máximo de {MaxBatchSize} produtos."));
        }

        var origin = string.IsNullOrWhiteSpace(request.Origin)
            ? FreightConstants.UnknownOrigin
            : request.Origin.Trim();
        var errors = new List<string>();
        var validItems = new Dictionary<string, ProductSyncItemRequest>(StringComparer.OrdinalIgnoreCase);

        for (var i = 0; i < products.Count; i++)
        {
            var item = products[i];
            if (item is null)
            {
                errors.Add($"Item {i}: objeto nulo.");
                continue;
            }

            var sku = item.Sku?.Trim();
            if (string.IsNullOrEmpty(sku))
            {
                errors.Add($"Item {i}: sku vazio.");
                continue;
            }

            if (sku.Length > MaxSkuLength)
            {
                errors.Add($"Item {i}: sku '{sku[..20]}...' excede {MaxSkuLength} caracteres.");
                continue;
            }

            if (item.GrossWeightKg < 0m || item.HeightCm < 0m || item.WidthCm < 0m || item.LengthCm < 0m)
            {
                errors.Add($"Item {i}: sku '{sku}' com peso/medida negativa.");
                continue;
            }

            if (validItems.ContainsKey(sku))
            {
                errors.Add($"Item {i}: sku '{sku}' duplicado no lote; prevaleceu o último.");
            }

            validItems[sku] = item;
        }

        var now = clock.GetUtcNow().UtcDateTime;
        var inserted = 0;
        var updated = 0;

        var keys = validItems.Keys.ToList();
        await using var tx = await db.Database.BeginTransactionAsync(ct);

        for (var offset = 0; offset < keys.Count; offset += ChunkSize)
        {
            var chunk = keys.Skip(offset).Take(ChunkSize).ToList();
            var existingBySku = await db.Products
                .Where(p => chunk.Contains(p.Sku))
                .ToDictionaryAsync(p => p.Sku, StringComparer.OrdinalIgnoreCase, ct);

            foreach (var sku in chunk)
            {
                var item = validItems[sku];
                var name = string.IsNullOrWhiteSpace(item.Name) ? sku : item.Name.Trim();
                if (name.Length > MaxNameLength)
                    name = name[..MaxNameLength];

                var driveLink = string.IsNullOrWhiteSpace(item.DriveLink) ? null : item.DriveLink.Trim();
                var realWeight = Math.Round(item.GrossWeightKg, 3);
                var height = Math.Round(item.HeightCm, 2);
                var width = Math.Round(item.WidthCm, 2);
                var length = Math.Round(item.LengthCm, 2);

                if (existingBySku.TryGetValue(sku, out var existing))
                {
                    existing.Name = name;
                    existing.RealWeightKg = realWeight;
                    existing.HeightCm = height;
                    existing.WidthCm = width;
                    existing.LengthCm = length;
                    existing.DriveLink = driveLink;
                    existing.UpdatedAt = now;
                    updated++;
                }
                else
                {
                    db.Products.Add(new Product
                    {
                        Sku = sku,
                        Name = name,
                        RealWeightKg = realWeight,
                        HeightCm = height,
                        WidthCm = width,
                        LengthCm = length,
                        DriveLink = driveLink,
                        UpdatedAt = now
                    });
                    inserted++;
                }
            }

            await db.SaveChangesAsync(ct);
        }

        await tx.CommitAsync(ct);

        var skipped = products.Count - (inserted + updated);
        return TypedResults.Ok(new ProductBatchSyncResponse(
            origin,
            products.Count,
            inserted,
            updated,
            skipped < 0 ? 0 : skipped,
            errors,
            now));
    }
}
