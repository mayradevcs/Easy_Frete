using System.Text.Json.Serialization;

namespace EasyFrete.Api.DTOs.Auth;

public sealed record ForgotPasswordBlockedResponse(
    string Error,
    [property: JsonPropertyName("bloqueadoAte")] DateTime LockedUntil);

public sealed record ResetTokenValidationResponse(
    bool Valid,
    [property: JsonPropertyName("expiraEm")] DateTime ExpiresAt);
