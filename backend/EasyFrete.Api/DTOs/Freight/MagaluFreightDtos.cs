using System.Text.Json.Serialization;

namespace EasyFrete.Api.DTOs.Freight;

public sealed record CalculateMagaluFreightRequest
{
    public string? Sku { get; init; }

    [JsonPropertyName("precoProduto")]
    public decimal ProductPrice { get; init; }

    public bool IsFulfillment { get; init; }

    [JsonPropertyName("reputacaoMaior97")]
    public bool HasHighReputation { get; init; }

    [JsonPropertyName("pesoRealKg")]
    public decimal RealWeightKg { get; init; }

    [JsonPropertyName("comprimentoCm")]
    public decimal LengthCm { get; init; }

    [JsonPropertyName("larguraCm")]
    public decimal WidthCm { get; init; }

    [JsonPropertyName("alturaCm")]
    public decimal HeightCm { get; init; }
}

public sealed record CalculateMagaluFreightResponse(
    string? Sku,
    [property: JsonPropertyName("nome")] string? Name,
    [property: JsonPropertyName("origemMedidas")] string MeasureSource,
    [property: JsonPropertyName("precoProduto")] decimal ProductPrice,
    bool IsFulfillment,
    [property: JsonPropertyName("reputacaoMaior97")] bool HasHighReputation,
    [property: JsonPropertyName("pesoRealKg")] decimal RealWeightKg,
    [property: JsonPropertyName("comprimentoCm")] decimal LengthCm,
    [property: JsonPropertyName("larguraCm")] decimal WidthCm,
    [property: JsonPropertyName("alturaCm")] decimal HeightCm,
    [property: JsonPropertyName("pesoCubadoKg")] decimal CubicWeightKg,
    [property: JsonPropertyName("pesoConsideradoKg")] decimal ConsideredWeightKg,
    [property: JsonPropertyName("maiorPesoTipo")] string DominantWeightType,
    [property: JsonPropertyName("faixaPrecoAplicada")] string AppliedPriceTier,
    [property: JsonPropertyName("faixaPesoAplicada")] string? AppliedWeightRange,
    [property: JsonPropertyName("modalidadeAplicada")] string AppliedModality,
    [property: JsonPropertyName("regraAplicada")] string AppliedRule,
    [property: JsonPropertyName("tarifaBase")] decimal BaseTariff,
    [property: JsonPropertyName("taxaFixaObrigatoria")] decimal MandatoryFixedFee,
    [property: JsonPropertyName("valorFinalFrete")] decimal FinalFreightAmount);
