using System.Text.Json.Serialization;

namespace EasyFrete.Api.DTOs.Admin;

public sealed record AdminUserPatchRequest
{
    [JsonPropertyName("nome")]
    public string? Name { get; init; }
    public string? Status { get; init; }
    public string? Role { get; init; }
    public string? Email { get; init; }
}

public sealed record AdminUserResponse(
    Guid Id,
    [property: JsonPropertyName("nome")] string Name,
    string Email,
    string Role,
    string Status,
    [property: JsonPropertyName("criadoEm")] DateTime CreatedAt,
    [property: JsonPropertyName("possuiPedidoExclusaoPendente")] bool HasPendingDeletionRequest = false);
