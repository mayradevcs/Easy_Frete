using EasyFrete.Api.Configuration;
using EasyFrete.Api.Data;
using EasyFrete.Api.DTOs.Common;
using EasyFrete.Api.DTOs.Tariffs;
using EasyFrete.Api.Endpoints.Filters;
using EasyFrete.Api.Models.Constants;
using EasyFrete.Api.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace EasyFrete.Api.Endpoints.Tariffs;

public static class AmazonTariffsEndpoints
{
    private const decimal MaxReasonableAmazonTariff = 5000m;

    public static void MapAmazonTariffsEndpoints(this RouteGroupBuilder api, ApiSettings settings)
    {
        api.MapGet("/tarifas/amazon/config", GetAmazonSettings)
            .RequireAuthorization()
            .RequireRateLimiting(RateLimitingConfiguration.ApiPolicy);

        api.MapPost("/tarifas/amazon/sync", SyncAmazonTariffs)
            .AddEndpointFilter(ApiKeyEndpointFilter.JwtOrApiKeyFilter(settings.SyncApiKey))
            .RequireRateLimiting(RateLimitingConfiguration.SyncPolicy);
    }

    private static async Task<IResult> GetAmazonSettings(
        AppDbContext db,
        CancellationToken ct)
    {
        var config = await db.AmazonSettings
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == FreightConstants.DefaultConfigId, ct);

        if (config is null)
        {
            return TypedResults.NotFound(new ErrorResponse(
                "Configuração de tarifas Amazon não carregada. Sincronize a planilha."));
        }

        return TypedResults.Ok(new AmazonSettingsResponse(
            UsesCubicWeight: config.UsesCubicWeight,
            WeightTablePriceThreshold: config.WeightTablePriceThreshold,
            WeightTableMaxKg: config.WeightTableMaxKg,
            DbaReferenceRegion: config.DbaReferenceRegion,
            MandatoryFixedFee: config.MandatoryFixedFee,
            UpdatedAt: config.UpdatedAt));
    }

    private static async Task<IResult> SyncAmazonTariffs(
        SyncAmazonTariffsRequest? request,
        AppDbContext db,
        TimeProvider clock,
        CancellationToken ct)
    {
        var validationError = ValidateAndNormalizePayload(
            request,
            out var dbaReferenceRegion,
            out var receivedIds,
            out var normalizedItems);

        if (validationError is not null)
        {
            return validationError;
        }

        var settings = request!.Settings!;
        var tariffs = request.Tariffs!;
        var origin = string.IsNullOrWhiteSpace(request.Origin)
            ? FreightConstants.UnknownOrigin
            : request.Origin.Trim();

        await using var tx = await db.Database.BeginTransactionAsync(ct);

        var now = clock.GetUtcNow().UtcDateTime;
        var existingSettings = await db.AmazonSettings
            .FirstOrDefaultAsync(c => c.Id == FreightConstants.DefaultConfigId, ct);

        if (existingSettings is not null)
        {
            existingSettings.UsesCubicWeight = settings.UsesCubicWeight;
            existingSettings.WeightTablePriceThreshold = Math.Round(settings.WeightTablePriceThreshold, 2);
            existingSettings.WeightTableMaxKg = Math.Round(settings.WeightTableMaxKg, 3);
            existingSettings.DbaReferenceRegion = dbaReferenceRegion;
            existingSettings.MandatoryFixedFee = Math.Round(settings.MandatoryFixedFee, 2);
            existingSettings.UpdatedAt = now;
        }
        else
        {
            db.AmazonSettings.Add(new AmazonSettings
            {
                Id = FreightConstants.DefaultConfigId,
                UsesCubicWeight = settings.UsesCubicWeight,
                WeightTablePriceThreshold = Math.Round(settings.WeightTablePriceThreshold, 2),
                WeightTableMaxKg = Math.Round(settings.WeightTableMaxKg, 3),
                DbaReferenceRegion = dbaReferenceRegion,
                MandatoryFixedFee = Math.Round(settings.MandatoryFixedFee, 2),
                UpdatedAt = now
            });
        }

        var existingTariffs = await db.AmazonTariffs.ToListAsync(ct);
        var existingById = existingTariffs.ToDictionary(tariff => tariff.Id);
        var inserted = 0;
        var updated = 0;

        foreach (var item in normalizedItems)
        {
            if (existingById.TryGetValue(item.Id, out var existing))
            {
                existing.Modality = item.Modality;
                existing.RuleType = item.RuleType;
                existing.WeightRangeDescription = item.WeightRangeDescription;
                existing.MinPrice = item.MinPrice;
                existing.MaxPrice = item.MaxPrice;
                existing.MinWeightKg = item.MinWeightKg;
                existing.MaxWeightKg = item.MaxWeightKg;
                existing.TariffAmount = item.TariffAmount;
                existing.CustomerShipping = item.CustomerShipping;
                updated++;
            }
            else
            {
                db.AmazonTariffs.Add(item);
                inserted++;
            }
        }

        var toRemove = existingTariffs.Where(tariff => !receivedIds.Contains(tariff.Id)).ToList();
        db.AmazonTariffs.RemoveRange(toRemove);

        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        return TypedResults.Ok(new TariffSyncResponse(
            origin,
            tariffs.Count,
            inserted,
            updated,
            toRemove.Count));
    }

    private static IResult? ValidateAndNormalizePayload(
        SyncAmazonTariffsRequest? request,
        out string dbaReferenceRegion,
        out HashSet<int> receivedIds,
        out List<AmazonTariff> normalizedItems)
    {
        dbaReferenceRegion = string.Empty;
        receivedIds = [];
        normalizedItems = [];

        var tariffs = request?.Tariffs;
        var settings = request?.Settings;
        if (request is null || tariffs is null || tariffs.Count == 0 || settings is null)
        {
            return TypedResults.BadRequest(new ErrorResponse(
                "Envie { origem, configuracao: {...}, tarifas: [...] } com configuração e ao menos uma tarifa."));
        }

        if (settings.WeightTablePriceThreshold <= 0m)
        {
            return TypedResults.BadRequest(new ErrorResponse(
                "Configuração inválida: limitePrecoTabelaPeso deve ser maior que zero."));
        }

        if (settings.WeightTableMaxKg <= 0m)
        {
            return TypedResults.BadRequest(new ErrorResponse(
                "Configuração inválida: limitePesoTabelaKg deve ser maior que zero."));
        }

        if (settings.MandatoryFixedFee < 0m)
        {
            return TypedResults.BadRequest(new ErrorResponse(
                "Configuração inválida: taxaFixaObrigatoria não pode ser negativa."));
        }

        var region = settings.DbaReferenceRegion?.Trim();
        if (string.IsNullOrWhiteSpace(region))
        {
            return TypedResults.BadRequest(new ErrorResponse(
                "Configuração inválida: regiaoReferenciaDba é obrigatória."));
        }

        dbaReferenceRegion = region;
        normalizedItems = new List<AmazonTariff>(tariffs.Count);

        foreach (var tariff in tariffs)
        {
            if (tariff.Id <= 0)
            {
                return TypedResults.BadRequest(new ErrorResponse(
                    $"Tarifa Amazon com Id inválido: {tariff.Id}."));
            }

            if (!receivedIds.Add(tariff.Id))
            {
                return TypedResults.BadRequest(new ErrorResponse(
                    $"Tarifa Amazon com Id duplicado no lote: {tariff.Id}."));
            }

            var modality = tariff.Modality?.Trim().ToUpperInvariant();
            if (modality is not (AmazonModalities.Dba or AmazonModalities.Fba))
            {
                return TypedResults.BadRequest(new ErrorResponse(
                    $"Tarifa Amazon com Id {tariff.Id} possui modalidade inválida (esperado DBA ou FBA)."));
            }

            var ruleType = tariff.RuleType?.Trim().ToUpperInvariant();
            if (ruleType is not (AmazonRuleTypes.Fixed or AmazonRuleTypes.WeightRange or AmazonRuleTypes.AdditionalKg))
            {
                return TypedResults.BadRequest(new ErrorResponse(
                    $"Tarifa Amazon com Id {tariff.Id} possui tipoRegra inválido (esperado FIXO, FAIXA_PESO ou KG_ADICIONAL)."));
            }

            var customerShipping = tariff.CustomerShipping?.Trim().ToUpperInvariant();
            if (customerShipping is not (AmazonCustomerShippingTypes.Free or AmazonCustomerShippingTypes.PaidByCustomer))
            {
                return TypedResults.BadRequest(new ErrorResponse(
                    $"Tarifa Amazon com Id {tariff.Id} possui freteCliente inválido (esperado GRATIS ou PAGO_PELO_CLIENTE)."));
            }

            var rangeDescription = tariff.WeightRangeDescription?.Trim();
            if (string.IsNullOrWhiteSpace(rangeDescription))
            {
                return TypedResults.BadRequest(new ErrorResponse(
                    $"Tarifa Amazon com Id {tariff.Id} possui descricaoFaixaPeso vazia."));
            }

            if (tariff.MinPrice < 0m || tariff.MaxPrice < tariff.MinPrice)
            {
                return TypedResults.BadRequest(new ErrorResponse(
                    $"Tarifa Amazon com Id {tariff.Id} possui faixa de preço inválida."));
            }

            if (tariff.MinWeightKg < 0m ||
                tariff.MaxWeightKg < tariff.MinWeightKg ||
                (ruleType == AmazonRuleTypes.WeightRange && tariff.MaxWeightKg <= tariff.MinWeightKg))
            {
                return TypedResults.BadRequest(new ErrorResponse(
                    $"Tarifa Amazon com Id {tariff.Id} possui faixa de peso inválida."));
            }

            if (tariff.TariffAmount < 0m)
            {
                return TypedResults.BadRequest(new ErrorResponse(
                    $"Tarifa Amazon com Id {tariff.Id} possui valor monetário negativo."));
            }

            if (tariff.TariffAmount > MaxReasonableAmazonTariff)
            {
                return TypedResults.BadRequest(new ErrorResponse(
                    $"Tarifa Amazon com Id {tariff.Id} possui valor acima do limite permitido ({tariff.TariffAmount}). Verifique se a célula foi convertida em data na planilha."));
            }

            normalizedItems.Add(new AmazonTariff
            {
                Id = tariff.Id,
                Modality = modality,
                RuleType = ruleType,
                WeightRangeDescription = rangeDescription,
                MinPrice = Math.Round(tariff.MinPrice, 2),
                MaxPrice = Math.Round(tariff.MaxPrice, 2),
                MinWeightKg = Math.Round(tariff.MinWeightKg, 3),
                MaxWeightKg = Math.Round(tariff.MaxWeightKg, 3),
                TariffAmount = Math.Round(tariff.TariffAmount, 2),
                CustomerShipping = customerShipping
            });
        }

        return null;
    }
}
