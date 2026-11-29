using System.Text.Json.Serialization;

namespace EasyFrete.Api.DTOs.Common;

public sealed record HealthResponse(
    string Status,
    DateTime Timestamp);

public sealed record ErrorResponse(string Error);

public sealed record MessageResponse(string Message);

public sealed record TariffSyncResponse(
    [property: JsonPropertyName("origem")] string Origin,
    [property: JsonPropertyName("totalRecebido")] int TotalReceived,
    [property: JsonPropertyName("inseridos")] int Inserted,
    [property: JsonPropertyName("atualizados")] int Updated,
    [property: JsonPropertyName("removidos")] int Removed);
