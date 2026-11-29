using EasyFrete.Api.Configuration;
using EasyFrete.Api.Data;
using EasyFrete.Api.DTOs.Common;
using EasyFrete.Api.DTOs.Tariffs;
using EasyFrete.Api.Endpoints.Filters;
using EasyFrete.Api.Models.Constants;
using EasyFrete.Api.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace EasyFrete.Api.Endpoints.Tariffs;

public static class MagaluTariffsEndpoints
{
    public static void MapMagaluTariffsEndpoints(this RouteGroupBuilder api, ApiSettings settings)
    {
        api.MapGet("/tarifas/magalu/config", GetMagaluSettings)
            .RequireAuthorization()
            .RequireRateLimiting(RateLimitingConfiguration.ApiPolicy);

        api.MapPost("/tarifas/magalu/sync", SyncMagaluTariffs)
            .AddEndpointFilter(ApiKeyEndpointFilter.JwtOrApiKeyFilter(settings.SyncApiKey))
            .RequireRateLimiting(RateLimitingConfiguration.SyncPolicy);
    }

    private static async Task<IResult> GetMagaluSettings(
        AppDbContext db,
        CancellationToken ct)
    {
        var config = await db.MagaluSettings
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == FreightConstants.DefaultConfigId, ct);

        if (config is null)
        {
            return TypedResults.NotFound(new ErrorResponse(
                "Configuração de tarifas Magalu não carregada. Sincronize a planilha."));
        }

        return TypedResults.Ok(new MagaluSettingsResponse(
            MandatoryFixedFee: config.MandatoryFixedFee,
            TableThreshold: config.TableThreshold,
            UpperTierThreshold: config.UpperTierThreshold,
            BelowThresholdFulfillmentPercent: config.BelowThresholdFulfillmentPercent,
            BelowThresholdCollectionPercent: config.BelowThresholdCollectionPercent,
            CubicWeightDivisor: config.CubicWeightDivisor,
            MinimumReputationPercent: config.MinimumReputationPercent,
            UpdatedAt: config.UpdatedAt));
    }

    private static async Task<IResult> SyncMagaluTariffs(
        SyncMagaluTariffsRequest? request,
        AppDbContext db,
        TimeProvider clock,
        CancellationToken ct)
    {
        var validationError = ValidateSyncPayload(request, out var receivedIds);
        if (validationError is not null)
        {
            return validationError;
        }

        var tariffs = request!.Tariffs!;
        var settings = request.Settings!;
        var origin = string.IsNullOrWhiteSpace(request.Origin)
            ? FreightConstants.UnknownOrigin
            : request.Origin.Trim();

        await using var tx = await db.Database.BeginTransactionAsync(ct);

        var now = clock.GetUtcNow().UtcDateTime;
        var existingSettings = await db.MagaluSettings
            .FirstOrDefaultAsync(c => c.Id == FreightConstants.DefaultConfigId, ct);

        if (existingSettings is not null)
        {
            existingSettings.MandatoryFixedFee = settings.MandatoryFixedFee;
            existingSettings.TableThreshold = settings.TableThreshold;
            existingSettings.UpperTierThreshold = settings.UpperTierThreshold;
            existingSettings.BelowThresholdFulfillmentPercent = settings.BelowThresholdFulfillmentPercent;
            existingSettings.BelowThresholdCollectionPercent = settings.BelowThresholdCollectionPercent;
            existingSettings.CubicWeightDivisor = settings.CubicWeightDivisor;
            existingSettings.MinimumReputationPercent = settings.MinimumReputationPercent;
            existingSettings.UpdatedAt = now;
        }
        else
        {
            db.MagaluSettings.Add(new MagaluSettings
            {
                Id = FreightConstants.DefaultConfigId,
                MandatoryFixedFee = settings.MandatoryFixedFee,
                TableThreshold = settings.TableThreshold,
                UpperTierThreshold = settings.UpperTierThreshold,
                BelowThresholdFulfillmentPercent = settings.BelowThresholdFulfillmentPercent,
                BelowThresholdCollectionPercent = settings.BelowThresholdCollectionPercent,
                CubicWeightDivisor = settings.CubicWeightDivisor,
                MinimumReputationPercent = settings.MinimumReputationPercent,
                UpdatedAt = now
            });
        }

        var existingTariffs = await db.MagaluTariffs.ToListAsync(ct);
        var existingById = existingTariffs.ToDictionary(tariff => tariff.Id);
        var inserted = 0;
        var updated = 0;

        foreach (var item in tariffs)
        {
            if (existingById.TryGetValue(item.Id, out var existing))
            {
                existing.RangeDescription = item.RangeDescription.Trim();
                existing.MinWeightKg = item.MinWeightKg;
                existing.MaxWeightKg = item.MaxWeightKg;
                existing.MidTierNoDiscount = item.MidTierNoDiscount;
                existing.MidTierWithDiscount97 = item.MidTierWithDiscount97;
                existing.MidTierFulfillment = item.MidTierFulfillment;
                existing.UpperTierNoDiscount = item.UpperTierNoDiscount;
                existing.UpperTierWithDiscount97 = item.UpperTierWithDiscount97;
                existing.UpperTierFulfillment = item.UpperTierFulfillment;
                updated++;
            }
            else
            {
                db.MagaluTariffs.Add(new MagaluTariff
                {
                    Id = item.Id,
                    RangeDescription = item.RangeDescription.Trim(),
                    MinWeightKg = item.MinWeightKg,
                    MaxWeightKg = item.MaxWeightKg,
                    MidTierNoDiscount = item.MidTierNoDiscount,
                    MidTierWithDiscount97 = item.MidTierWithDiscount97,
                    MidTierFulfillment = item.MidTierFulfillment,
                    UpperTierNoDiscount = item.UpperTierNoDiscount,
                    UpperTierWithDiscount97 = item.UpperTierWithDiscount97,
                    UpperTierFulfillment = item.UpperTierFulfillment
                });
                inserted++;
            }
        }

        var toRemove = existingTariffs.Where(tariff => !receivedIds.Contains(tariff.Id)).ToList();
        db.MagaluTariffs.RemoveRange(toRemove);

        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        return TypedResults.Ok(new TariffSyncResponse(
            origin,
            tariffs.Count,
            inserted,
            updated,
            toRemove.Count));
    }

    private static IResult? ValidateSyncPayload(
        SyncMagaluTariffsRequest? request,
        out HashSet<int> receivedIds)
    {
        receivedIds = [];
        var tariffs = request?.Tariffs;
        var settings = request?.Settings;

        if (request is null || tariffs is null || tariffs.Count == 0 || settings is null)
        {
            return TypedResults.BadRequest(new ErrorResponse(
                "Envie { origem, configuracao: {...}, tarifas: [...] } com configuração e ao menos uma tarifa."));
        }

        if (settings.MandatoryFixedFee < 0m)
        {
            return TypedResults.BadRequest(new ErrorResponse(
                "Configuração inválida: taxaFixaObrigatoria não pode ser negativa."));
        }

        if (settings.TableThreshold <= 0m || settings.UpperTierThreshold <= settings.TableThreshold)
        {
            return TypedResults.BadRequest(new ErrorResponse(
                "Configuração inválida: limiteTabela deve ser maior que zero e limiteAcima199 maior que limiteTabela."));
        }

        if (settings.BelowThresholdFulfillmentPercent <= 0m || settings.BelowThresholdFulfillmentPercent > 100m ||
            settings.BelowThresholdCollectionPercent <= 0m || settings.BelowThresholdCollectionPercent > 100m)
        {
            return TypedResults.BadRequest(new ErrorResponse(
                "Configuração inválida: percentuais abaixo do limite devem estar entre 0 e 100."));
        }

        if (settings.CubicWeightDivisor <= 0m)
        {
            return TypedResults.BadRequest(new ErrorResponse(
                "Configuração inválida: divisorCubagem deve ser maior que zero."));
        }

        if (settings.MinimumReputationPercent <= 0m || settings.MinimumReputationPercent > 100m)
        {
            return TypedResults.BadRequest(new ErrorResponse(
                "Configuração inválida: percentualReputacaoMinima deve estar entre 0 e 100."));
        }

        foreach (var tariff in tariffs)
        {
            if (tariff.Id <= 0)
            {
                return TypedResults.BadRequest(new ErrorResponse(
                    $"Tarifa com Id inválido: {tariff.Id}."));
            }

            if (!receivedIds.Add(tariff.Id))
            {
                return TypedResults.BadRequest(new ErrorResponse(
                    $"Tarifa com Id duplicado no lote: {tariff.Id}."));
            }

            if (string.IsNullOrWhiteSpace(tariff.RangeDescription))
            {
                return TypedResults.BadRequest(new ErrorResponse(
                    $"Tarifa com Id {tariff.Id} possui DescricaoFaixa vazia."));
            }

            if (tariff.MaxWeightKg <= tariff.MinWeightKg)
            {
                return TypedResults.BadRequest(new ErrorResponse(
                    $"Tarifa com Id {tariff.Id} possui PesoMaxKg inválido."));
            }

            decimal[] monetaryValues =
            [
                tariff.MidTierNoDiscount,
                tariff.MidTierWithDiscount97,
                tariff.MidTierFulfillment,
                tariff.UpperTierNoDiscount,
                tariff.UpperTierWithDiscount97,
                tariff.UpperTierFulfillment
            ];

            if (monetaryValues.Any(value => value <= 0m))
            {
                return TypedResults.BadRequest(new ErrorResponse(
                    $"Tarifa com Id {tariff.Id} possui valor monetário inválido (deve ser maior que zero)."));
            }
        }

        return null;
    }
}
