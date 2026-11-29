using EasyFrete.Api.Data;
using EasyFrete.Api.DTOs.Freight;
using EasyFrete.Api.Models.Constants;
using EasyFrete.Api.Services.Formatting;
using EasyFrete.Api.Services.Results;
using Microsoft.EntityFrameworkCore;

namespace EasyFrete.Api.Services.Freight;

public sealed class AmazonFreightService(AppDbContext db) : IAmazonFreightService
{
    public async Task<ServiceResult<CalculateAmazonFreightResponse>> CalculateAsync(
        CalculateAmazonFreightRequest request,
        CancellationToken ct = default)
    {
        if (request.ProductPrice <= 0m)
        {
            return ServiceResult<CalculateAmazonFreightResponse>.Fail(
                StatusCodes.Status400BadRequest,
                "precoProduto deve ser maior que zero.");
        }

        if (request.RealWeightKg < 0m)
        {
            return ServiceResult<CalculateAmazonFreightResponse>.Fail(
                StatusCodes.Status400BadRequest,
                "pesoRealKg não pode ser negativo.");
        }

        var modality = request.Modality?.Trim().ToUpperInvariant();
        if (modality is not (AmazonModalities.Dba or AmazonModalities.Fba))
        {
            return ServiceResult<CalculateAmazonFreightResponse>.Fail(
                StatusCodes.Status400BadRequest,
                "modalidade deve ser DBA ou FBA.");
        }

        var config = await db.AmazonSettings
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == FreightConstants.DefaultConfigId, ct);

        if (config is null)
        {
            return ServiceResult<CalculateAmazonFreightResponse>.Fail(
                StatusCodes.Status500InternalServerError,
                "Configuração de tarifas Amazon não carregada.");
        }

        var price = request.ProductPrice;
        var realWeight = request.RealWeightKg;
        var length = 0m;
        var width = 0m;
        var height = 0m;

        var sku = request.Sku?.Trim();
        string? responseSku = string.IsNullOrEmpty(sku) ? null : sku;
        string? productName = null;
        var measureSource = FreightConstants.RequestMeasureSource;

        if (!string.IsNullOrEmpty(sku))
        {
            var product = await db.Products
                .AsNoTracking()
                .FirstOrDefaultAsync(p => p.Sku == sku, ct);

            if (product is null)
            {
                if (realWeight <= 0m && price >= config.WeightTablePriceThreshold)
                {
                    return ServiceResult<CalculateAmazonFreightResponse>.Fail(
                        StatusCodes.Status404NotFound,
                        $"SKU '{sku}' não encontrado e peso não informado.");
                }
            }
            else
            {
                if (realWeight <= 0m)
                {
                    realWeight = product.RealWeightKg;
                    measureSource = FreightConstants.CatalogSkuMeasureSource;
                }

                // Dimensions returned purely for visual inspection (Amazon freight uses real weight only).
                length = product.LengthCm;
                width = product.WidthCm;
                height = product.HeightCm;
                responseSku = product.Sku;
                productName = product.Name;
            }
        }

        // SQLite does not support server-side decimal ordering/comparison: filter modality in SQL and bands in memory.
        var modalityTariffs = await db.AmazonTariffs
            .AsNoTracking()
            .Where(t => t.Modality == modality)
            .ToListAsync(ct);

        if (modalityTariffs.Count == 0)
        {
            return ServiceResult<CalculateAmazonFreightResponse>.Fail(
                StatusCodes.Status500InternalServerError,
                $"Tabela de tarifas Amazon ({modality}) não carregada.");
        }

        string ruleType;
        string weightRangeDescription;
        string customerShipping;
        decimal baseTariff;
        var excessKg = 0;
        var additionalKgTariff = 0m;
        var excessKgAmount = 0m;

        if (price < config.WeightTablePriceThreshold)
        {
            // Case 1: Price below weight-table threshold -> FIXED rule (weight independent).
            var fixedBand = modalityTariffs
                .Where(t => t.RuleType == AmazonRuleTypes.Fixed &&
                            price >= t.MinPrice &&
                            price <= t.MaxPrice)
                .OrderBy(t => t.MaxPrice)
                .FirstOrDefault();

            if (fixedBand is null)
            {
                return ServiceResult<CalculateAmazonFreightResponse>.Fail(
                    StatusCodes.Status422UnprocessableEntity,
                    $"Nenhuma tarifa Amazon ({modality}) encontrada para o preço informado.");
            }

            ruleType = AmazonRuleTypes.Fixed;
            weightRangeDescription = fixedBand.WeightRangeDescription;
            customerShipping = fixedBand.CustomerShipping;
            baseTariff = fixedBand.TariffAmount;
        }
        else
        {
            if (realWeight <= 0m)
            {
                return ServiceResult<CalculateAmazonFreightResponse>.Fail(
                    StatusCodes.Status400BadRequest,
                    $"Para preço a partir de {FreightFormattingHelpers.FormatBrl(config.WeightTablePriceThreshold)} informe o peso real ou um SKU cadastrado.");
            }

            if (realWeight <= config.WeightTableMaxKg)
            {
                // Case 2: Price >= threshold and Weight <= table max -> WEIGHT_RANGE.
                // Ascending sort by MaxWeightKg guarantees deterministic matching on exact boundaries (e.g., 0.10 kg, 0.25 kg).
                var weightBand = modalityTariffs
                    .Where(t => t.RuleType == AmazonRuleTypes.WeightRange &&
                                price >= t.MinPrice &&
                                price <= t.MaxPrice &&
                                realWeight <= t.MaxWeightKg)
                    .OrderBy(t => t.MaxWeightKg)
                    .FirstOrDefault();

                if (weightBand is null)
                {
                    return ServiceResult<CalculateAmazonFreightResponse>.Fail(
                        StatusCodes.Status422UnprocessableEntity,
                        $"Nenhuma faixa de peso Amazon ({modality}) encontrada para o preço e peso informados.");
                }

                ruleType = AmazonRuleTypes.WeightRange;
                weightRangeDescription = weightBand.WeightRangeDescription;
                customerShipping = weightBand.CustomerShipping;
                baseTariff = weightBand.TariffAmount;
            }
            else
            {
                // Case 3: Price >= threshold and Weight > table max -> highest WEIGHT_RANGE + ADDITIONAL_KG.
                var baseBand = modalityTariffs
                    .Where(t => t.RuleType == AmazonRuleTypes.WeightRange &&
                                price >= t.MinPrice &&
                                price <= t.MaxPrice)
                    .OrderByDescending(t => t.MaxWeightKg)
                    .FirstOrDefault();

                var excessRule = modalityTariffs
                    .Where(t => t.RuleType == AmazonRuleTypes.AdditionalKg &&
                                price >= t.MinPrice &&
                                price <= t.MaxPrice)
                    .OrderBy(t => t.MaxPrice)
                    .FirstOrDefault();

                if (baseBand is null || excessRule is null)
                {
                    return ServiceResult<CalculateAmazonFreightResponse>.Fail(
                        StatusCodes.Status422UnprocessableEntity,
                        $"Regra de quilo adicional Amazon ({modality}) não encontrada para a faixa de preço informada.");
                }

                excessKg = (int)Math.Ceiling(realWeight - config.WeightTableMaxKg);
                baseTariff = baseBand.TariffAmount;
                additionalKgTariff = excessRule.TariffAmount;
                excessKgAmount = Math.Round(excessKg * additionalKgTariff, 2);
                ruleType = AmazonRuleTypes.AdditionalKg;
                weightRangeDescription = baseBand.WeightRangeDescription;
                customerShipping = string.IsNullOrWhiteSpace(excessRule.CustomerShipping)
                    ? baseBand.CustomerShipping
                    : excessRule.CustomerShipping;
            }
        }

        var finalAmount = Math.Round(baseTariff + excessKgAmount + config.MandatoryFixedFee, 2);

        var response = new CalculateAmazonFreightResponse(
            Sku: responseSku,
            Name: productName,
            MeasureSource: measureSource,
            ProductPrice: FreightFormattingHelpers.Money(price),
            Modality: modality,
            RuleType: ruleType,
            WeightRangeDescription: weightRangeDescription,
            CustomerShipping: customerShipping,
            RealWeightKg: FreightFormattingHelpers.Measure(realWeight),
            LengthCm: FreightFormattingHelpers.Measure(length),
            WidthCm: FreightFormattingHelpers.Measure(width),
            HeightCm: FreightFormattingHelpers.Measure(height),
            BaseTariff: FreightFormattingHelpers.Money(baseTariff),
            ExcessKg: excessKg,
            AdditionalKgTariff: FreightFormattingHelpers.Money(additionalKgTariff),
            ExcessKgAmount: FreightFormattingHelpers.Money(excessKgAmount),
            MandatoryFixedFee: FreightFormattingHelpers.Money(config.MandatoryFixedFee),
            FinalFreightAmount: FreightFormattingHelpers.Money(finalAmount));

        return ServiceResult<CalculateAmazonFreightResponse>.Ok(response);
    }
}
