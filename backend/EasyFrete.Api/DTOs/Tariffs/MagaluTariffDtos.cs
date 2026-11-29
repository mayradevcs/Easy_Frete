using System.Text.Json.Serialization;

namespace EasyFrete.Api.DTOs.Tariffs;

public sealed record MagaluTariffSyncItemRequest
{
    public int Id { get; init; }

    [JsonPropertyName("descricaoFaixa")]
    public string RangeDescription { get; init; } = string.Empty;

    [JsonPropertyName("pesoMinKg")]
    public decimal MinWeightKg { get; init; }

    [JsonPropertyName("pesoMaxKg")]
    public decimal MaxWeightKg { get; init; }

    [JsonPropertyName("de79a199SemDesconto")]
    public decimal MidTierNoDiscount { get; init; }

    [JsonPropertyName("de79a199ComDesconto97")]
    public decimal MidTierWithDiscount97 { get; init; }

    [JsonPropertyName("de79a199Fulfillment")]
    public decimal MidTierFulfillment { get; init; }

    [JsonPropertyName("acima199SemDesconto")]
    public decimal UpperTierNoDiscount { get; init; }

    [JsonPropertyName("acima199ComDesconto97")]
    public decimal UpperTierWithDiscount97 { get; init; }

    [JsonPropertyName("acima199Fulfillment")]
    public decimal UpperTierFulfillment { get; init; }
}

public sealed record MagaluSettingsSyncRequest
{
    [JsonPropertyName("taxaFixaObrigatoria")]
    public decimal MandatoryFixedFee { get; init; }

    [JsonPropertyName("limiteTabela")]
    public decimal TableThreshold { get; init; }

    [JsonPropertyName("limiteAcima199")]
    public decimal UpperTierThreshold { get; init; }

    [JsonPropertyName("percentualAbaixoLimiteFulfillment")]
    public decimal BelowThresholdFulfillmentPercent { get; init; }

    [JsonPropertyName("percentualAbaixoLimiteColeta")]
    public decimal BelowThresholdCollectionPercent { get; init; }

    [JsonPropertyName("divisorCubagem")]
    public decimal CubicWeightDivisor { get; init; }

    [JsonPropertyName("percentualReputacaoMinima")]
    public decimal MinimumReputationPercent { get; init; }
}

public sealed record SyncMagaluTariffsRequest
{
    [JsonPropertyName("origem")]
    public string? Origin { get; init; }

    [JsonPropertyName("configuracao")]
    public MagaluSettingsSyncRequest? Settings { get; init; }

    [JsonPropertyName("tarifas")]
    public List<MagaluTariffSyncItemRequest>? Tariffs { get; init; }
}

public sealed record MagaluSettingsResponse(
    [property: JsonPropertyName("taxaFixaObrigatoria")] decimal MandatoryFixedFee,
    [property: JsonPropertyName("limiteTabela")] decimal TableThreshold,
    [property: JsonPropertyName("limiteAcima199")] decimal UpperTierThreshold,
    [property: JsonPropertyName("percentualAbaixoLimiteFulfillment")] decimal BelowThresholdFulfillmentPercent,
    [property: JsonPropertyName("percentualAbaixoLimiteColeta")] decimal BelowThresholdCollectionPercent,
    [property: JsonPropertyName("divisorCubagem")] decimal CubicWeightDivisor,
    [property: JsonPropertyName("percentualReputacaoMinima")] decimal MinimumReputationPercent,
    [property: JsonPropertyName("atualizadoEm")] DateTime UpdatedAt);
