using System.Text.Json.Serialization;

namespace EasyFrete.Api.DTOs.Products;

public sealed record ProductSyncItemRequest
{
    public string? Sku { get; init; }

    [JsonPropertyName("nome")]
    public string? Name { get; init; }

    [JsonPropertyName("pesoBruto")]
    public decimal GrossWeightKg { get; init; }

    [JsonPropertyName("alturaCm")]
    public decimal HeightCm { get; init; }

    [JsonPropertyName("larguraCm")]
    public decimal WidthCm { get; init; }

    [JsonPropertyName("comprimentoCm")]
    public decimal LengthCm { get; init; }

    [JsonPropertyName("linkDrive")]
    public string? DriveLink { get; init; }
}

public sealed record ProductBatchSyncRequest
{
    [JsonPropertyName("origem")]
    public string? Origin { get; init; }

    [JsonPropertyName("produtos")]
    public List<ProductSyncItemRequest?>? Products { get; init; }
}

public sealed record ProductBatchSyncResponse(
    [property: JsonPropertyName("origem")] string Origin,
    [property: JsonPropertyName("recebidos")] int Received,
    [property: JsonPropertyName("inseridos")] int Inserted,
    [property: JsonPropertyName("atualizados")] int Updated,
    [property: JsonPropertyName("ignorados")] int Skipped,
    [property: JsonPropertyName("erros")] IReadOnlyList<string> Errors,
    [property: JsonPropertyName("processadoEm")] DateTime ProcessedAt);
