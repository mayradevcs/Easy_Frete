using System.Text.Json.Serialization;

namespace EasyFrete.Api.DTOs.Auth;

public sealed record LoginRequest
{
    public string? Email { get; init; }
    public string? Password { get; init; }
}

public sealed record RegisterRequest
{
    [JsonPropertyName("nome")]
    public string? Name { get; init; }
    public string? Email { get; init; }
    public string? Password { get; init; }
}
