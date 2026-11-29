using System.Text.Json.Serialization;

namespace EasyFrete.Api.DTOs.Admin;

public sealed record CreateDeletionRequest
{
    [JsonPropertyName("usuarioAlvoId")]
    public Guid TargetUserId { get; init; }

    [JsonPropertyName("motivo")]
    public string? Reason { get; init; }
}

public sealed record DecideDeletionRequest
{
    [JsonPropertyName("observacao")]
    public string? Notes { get; init; }
}

public sealed record DeletionRequestResponse(
    Guid Id,
    [property: JsonPropertyName("usuarioAlvoId")] Guid? TargetUserId,
    [property: JsonPropertyName("usuarioAlvoNome")] string TargetUserName,
    [property: JsonPropertyName("usuarioAlvoEmail")] string TargetUserEmail,
    [property: JsonPropertyName("solicitadoPorId")] Guid? RequestedById,
    [property: JsonPropertyName("solicitadoPorNome")] string RequestedByName,
    [property: JsonPropertyName("motivo")] string Reason,
    string Status,
    [property: JsonPropertyName("criadoEm")] DateTime CreatedAt,
    [property: JsonPropertyName("decididoPorId")] Guid? DecidedById,
    [property: JsonPropertyName("decididoPorNome")] string? DecidedByName,
    [property: JsonPropertyName("observacaoDecisao")] string? DecisionNotes,
    [property: JsonPropertyName("decididoEm")] DateTime? DecidedAt);
