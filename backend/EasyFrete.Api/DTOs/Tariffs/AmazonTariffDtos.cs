using System.Text.Json.Serialization;

namespace EasyFrete.Api.DTOs.Tariffs;

public sealed record AmazonSettingsSyncRequest
{
    [JsonPropertyName("usaPesoCubado")]
    public bool UsesCubicWeight { get; init; }

    [JsonPropertyName("limitePrecoTabelaPeso")]
    public decimal WeightTablePriceThreshold { get; init; }

    [JsonPropertyName("limitePesoTabelaKg")]
    public decimal WeightTableMaxKg { get; init; }

    [JsonPropertyName("regiaoReferenciaDba")]
    public string? DbaReferenceRegion { get; init; }

    [JsonPropertyName("taxaFixaObrigatoria")]
    public decimal MandatoryFixedFee { get; init; }
}

public sealed record AmazonTariffSyncItemRequest
{
    public int Id { get; init; }

    [JsonPropertyName("modalidade")]
    public string? Modality { get; init; }

    [JsonPropertyName("tipoRegra")]
    public string? RuleType { get; init; }

    [JsonPropertyName("descricaoFaixaPeso")]
    public string? WeightRangeDescription { get; init; }

    [JsonPropertyName("precoMin")]
    public decimal MinPrice { get; init; }

    [JsonPropertyName("precoMax")]
    public decimal MaxPrice { get; init; }

    [JsonPropertyName("pesoMinKg")]
    public decimal MinWeightKg { get; init; }

    [JsonPropertyName("pesoMaxKg")]
    public decimal MaxWeightKg { get; init; }

    [JsonPropertyName("tarifa")]
    public decimal TariffAmount { get; init; }

    [JsonPropertyName("freteCliente")]
    public string? CustomerShipping { get; init; }
}

public sealed record SyncAmazonTariffsRequest
{
    [JsonPropertyName("origem")]
    public string? Origin { get; init; }

    [JsonPropertyName("configuracao")]
    public AmazonSettingsSyncRequest? Settings { get; init; }

    [JsonPropertyName("tarifas")]
    public List<AmazonTariffSyncItemRequest>? Tariffs { get; init; }
}

public sealed record AmazonSettingsResponse(
    [property: JsonPropertyName("usaPesoCubado")] bool UsesCubicWeight,
    [property: JsonPropertyName("limitePrecoTabelaPeso")] decimal WeightTablePriceThreshold,
    [property: JsonPropertyName("limitePesoTabelaKg")] decimal WeightTableMaxKg,
    [property: JsonPropertyName("regiaoReferenciaDba")] string DbaReferenceRegion,
    [property: JsonPropertyName("taxaFixaObrigatoria")] decimal MandatoryFixedFee,
    [property: JsonPropertyName("atualizadoEm")] DateTime UpdatedAt);
