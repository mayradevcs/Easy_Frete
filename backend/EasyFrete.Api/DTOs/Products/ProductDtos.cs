using System.Text.Json.Serialization;

namespace EasyFrete.Api.DTOs.Products;

public sealed record ProductResponse(
    string Sku,
    [property: JsonPropertyName("nome")] string Name,
    [property: JsonPropertyName("pesoRealKg")] decimal RealWeightKg,
    [property: JsonPropertyName("comprimentoCm")] decimal LengthCm,
    [property: JsonPropertyName("larguraCm")] decimal WidthCm,
    [property: JsonPropertyName("alturaCm")] decimal HeightCm,
    [property: JsonPropertyName("atualizadoEm")] DateTime UpdatedAt,
    [property: JsonPropertyName("linkDrive")] string? DriveLink);
