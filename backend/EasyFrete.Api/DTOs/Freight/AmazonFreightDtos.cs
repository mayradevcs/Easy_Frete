using System.Text.Json.Serialization;

namespace EasyFrete.Api.DTOs.Freight;

public sealed record CalculateAmazonFreightRequest
{
    public string? Sku { get; init; }

    [JsonPropertyName("precoProduto")]
    public decimal ProductPrice { get; init; }

    [JsonPropertyName("pesoRealKg")]
    public decimal RealWeightKg { get; init; }

    [JsonPropertyName("modalidade")]
    public string? Modality { get; init; }
}

public sealed record CalculateAmazonFreightResponse(
    string? Sku,
    [property: JsonPropertyName("nome")] string? Name,
    [property: JsonPropertyName("origemMedidas")] string MeasureSource,
    [property: JsonPropertyName("precoProduto")] decimal ProductPrice,
    [property: JsonPropertyName("modalidade")] string Modality,
    [property: JsonPropertyName("tipoRegra")] string RuleType,
    [property: JsonPropertyName("descricaoFaixaPeso")] string WeightRangeDescription,
    [property: JsonPropertyName("freteCliente")] string CustomerShipping,
    [property: JsonPropertyName("pesoRealKg")] decimal RealWeightKg,
    [property: JsonPropertyName("comprimentoCm")] decimal LengthCm,
    [property: JsonPropertyName("larguraCm")] decimal WidthCm,
    [property: JsonPropertyName("alturaCm")] decimal HeightCm,
    [property: JsonPropertyName("tarifaBase")] decimal BaseTariff,
    [property: JsonPropertyName("kgExcedentes")] int ExcessKg,
    [property: JsonPropertyName("tarifaKgAdicional")] decimal AdditionalKgTariff,
    [property: JsonPropertyName("valorKgExcedente")] decimal ExcessKgAmount,
    [property: JsonPropertyName("taxaFixaObrigatoria")] decimal MandatoryFixedFee,
    [property: JsonPropertyName("valorFinalFrete")] decimal FinalFreightAmount);
