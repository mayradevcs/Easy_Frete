using System.Text.Json.Serialization;

namespace EasyFrete.Api.DTOs.Auth;

public sealed record UserSummaryResponse(
    Guid Id,
    [property: JsonPropertyName("nome")] string Name,
    string Email,
    string Role,
    string Status);

public sealed record LoginResponse(
    [property: JsonPropertyName("usuario")] UserSummaryResponse User,
    [property: JsonPropertyName("accessToken")] string AccessToken);
