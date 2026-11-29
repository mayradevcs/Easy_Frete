using EasyFrete.Api.Data;
using EasyFrete.Api.DTOs.Freight;
using EasyFrete.Api.Models.Constants;
using EasyFrete.Api.Services.Formatting;
using EasyFrete.Api.Services.Results;
using Microsoft.EntityFrameworkCore;

namespace EasyFrete.Api.Services.Freight;

public sealed class MagaluFreightService(AppDbContext db) : IMagaluFreightService
{
    public async Task<ServiceResult<CalculateMagaluFreightResponse>> CalculateAsync(
        CalculateMagaluFreightRequest request,
        CancellationToken ct = default)
    {
        if (request.ProductPrice <= 0m)
        {
            return ServiceResult<CalculateMagaluFreightResponse>.Fail(
                StatusCodes.Status400BadRequest,
                "precoProduto deve ser maior que zero.");
        }

        if (request.RealWeightKg < 0m || request.LengthCm < 0m || request.WidthCm < 0m || request.HeightCm < 0m)
        {
            return ServiceResult<CalculateMagaluFreightResponse>.Fail(
                StatusCodes.Status400BadRequest,
                "Peso e medidas não podem ser negativos.");
        }

        var config = await db.MagaluSettings
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == FreightConstants.DefaultConfigId, ct);

        if (config is null)
        {
            return ServiceResult<CalculateMagaluFreightResponse>.Fail(
                StatusCodes.Status500InternalServerError,
                "Configuração de tarifas Magalu não carregada.");
        }

        var realWeight = request.RealWeightKg;
        var length = request.LengthCm;
        var width = request.WidthCm;
        var height = request.HeightCm;

        var sku = request.Sku?.Trim();
        string? responseSku = string.IsNullOrEmpty(sku) ? null : sku;
        string? productName = null;
        var measureSource = FreightConstants.RequestMeasureSource;
        var price = request.ProductPrice;

        // 1. Lookup dimensions from catalog when missing (case-insensitive via NOCASE collation on Sku).
        var missingMeasurement = realWeight <= 0m || length <= 0m || width <= 0m || height <= 0m;
        if (!string.IsNullOrEmpty(sku) && missingMeasurement)
        {
            var product = await db.Products
                .AsNoTracking()
                .FirstOrDefaultAsync(p => p.Sku == sku, ct);

            if (product is null)
            {
                if (price >= config.TableThreshold)
                {
                    return ServiceResult<CalculateMagaluFreightResponse>.Fail(
                        StatusCodes.Status404NotFound,
                        $"SKU '{sku}' não encontrado e medidas não informadas.");
                }
            }
            else
            {
                if (realWeight <= 0m) realWeight = product.RealWeightKg;
                if (length <= 0m) length = product.LengthCm;
                if (width <= 0m) width = product.WidthCm;
                if (height <= 0m) height = product.HeightCm;

                responseSku = product.Sku;
                productName = product.Name;
                measureSource = FreightConstants.CatalogSkuMeasureSource;
            }
        }

        // 2. Cubic weight and 3. Real vs Cubic comparison.
        var cubicWeight = Math.Round((length * width * height) / config.CubicWeightDivisor, 3);
        var consideredWeight = Math.Max(realWeight, cubicWeight);
        var dominantWeightType = cubicWeight > realWeight
            ? FreightConstants.CubicWeightType
            : FreightConstants.RealWeightType;

        // 4. Tariff resolution.
        decimal baseTariff;
        string appliedPriceTier;
        string? appliedWeightRange = null;
        string appliedModality;
        string appliedRule;

        if (price < config.TableThreshold)
        {
            var percentConfig = request.IsFulfillment
                ? config.BelowThresholdFulfillmentPercent
                : config.BelowThresholdCollectionPercent;
            baseTariff = Math.Round(price * (percentConfig / 100m), 2);
            appliedPriceTier = $"Abaixo de {FreightFormattingHelpers.FormatBrl(config.TableThreshold)}";
            appliedModality = request.IsFulfillment
                ? $"Fulfillment ({FreightFormattingHelpers.FormatPercent(percentConfig)}%)"
                : $"Coleta e Entrega ({FreightFormattingHelpers.FormatPercent(percentConfig)}%)";
            appliedRule = request.IsFulfillment
                ? FreightConstants.MagaluFulfillmentPercentRule
                : FreightConstants.MagaluCollectionPercentRule;
        }
        else
        {
            if (consideredWeight <= 0m)
            {
                return ServiceResult<CalculateMagaluFreightResponse>.Fail(
                    StatusCodes.Status400BadRequest,
                    $"Para preço a partir de {FreightFormattingHelpers.FormatBrl(config.TableThreshold)} informe peso/medidas ou um SKU cadastrado.");
            }

            // SQLite does not support server-side decimal ordering/comparison: filter table in memory.
            var tariffs = await db.MagaluTariffs.AsNoTracking().ToListAsync(ct);
            if (tariffs.Count == 0)
            {
                return ServiceResult<CalculateMagaluFreightResponse>.Fail(
                    StatusCodes.Status500InternalServerError,
                    "Tabela de tarifas Magalu não carregada.");
            }

            var weightBand = tariffs
                .OrderBy(t => t.MaxWeightKg)
                .FirstOrDefault(t => consideredWeight <= t.MaxWeightKg)
                ?? tariffs.OrderByDescending(t => t.MaxWeightKg).First();

            var isUpperTier = price > config.UpperTierThreshold;

            if (request.IsFulfillment)
            {
                baseTariff = isUpperTier ? weightBand.UpperTierFulfillment : weightBand.MidTierFulfillment;
            }
            else if (request.HasHighReputation)
            {
                baseTariff = isUpperTier ? weightBand.UpperTierWithDiscount97 : weightBand.MidTierWithDiscount97;
            }
            else
            {
                baseTariff = isUpperTier ? weightBand.UpperTierNoDiscount : weightBand.MidTierNoDiscount;
            }

            var modalityKey = request.IsFulfillment
                ? "FULFILLMENT"
                : request.HasHighReputation ? "REPUTACAO_COM_DESCONTO" : "SEM_DESCONTO";

            appliedPriceTier = isUpperTier
                ? $"Acima de {FreightFormattingHelpers.FormatBrl(config.UpperTierThreshold)}"
                : $"{FreightFormattingHelpers.FormatBrl(config.TableThreshold)} – {FreightFormattingHelpers.FormatBrl(config.UpperTierThreshold)}";
            appliedWeightRange = weightBand.RangeDescription;
            appliedModality = request.IsFulfillment
                ? "Fulfillment"
                : request.HasHighReputation
                    ? $"Reputação > {FreightFormattingHelpers.FormatPercent(config.MinimumReputationPercent)}%"
                    : "Sem desconto";
            appliedRule = $"TABELA_{modalityKey}_{(isUpperTier ? "FAIXA_SUPERIOR" : "FAIXA_INTERMEDIARIA")}";
        }

        // 5. Mandatory fixed fee and final freight cost (never adds product price).
        var finalAmount = Math.Round(baseTariff + config.MandatoryFixedFee, 2);

        var response = new CalculateMagaluFreightResponse(
            Sku: responseSku,
            Name: productName,
            MeasureSource: measureSource,
            ProductPrice: FreightFormattingHelpers.Money(price),
            IsFulfillment: request.IsFulfillment,
            HasHighReputation: request.HasHighReputation,
            RealWeightKg: FreightFormattingHelpers.Measure(realWeight),
            LengthCm: FreightFormattingHelpers.Measure(length),
            WidthCm: FreightFormattingHelpers.Measure(width),
            HeightCm: FreightFormattingHelpers.Measure(height),
            CubicWeightKg: FreightFormattingHelpers.Measure(cubicWeight),
            ConsideredWeightKg: FreightFormattingHelpers.Measure(consideredWeight),
            DominantWeightType: dominantWeightType,
            AppliedPriceTier: appliedPriceTier,
            AppliedWeightRange: appliedWeightRange,
            AppliedModality: appliedModality,
            AppliedRule: appliedRule,
            BaseTariff: FreightFormattingHelpers.Money(baseTariff),
            MandatoryFixedFee: FreightFormattingHelpers.Money(config.MandatoryFixedFee),
            FinalFreightAmount: FreightFormattingHelpers.Money(finalAmount));

        return ServiceResult<CalculateMagaluFreightResponse>.Ok(response);
    }
}
