namespace EasyFrete.Api.DTOs.Auth;

public sealed record ForgotPasswordRequest
{
    public string? Email { get; init; }
}

public sealed record ResetPasswordRequest
{
    public string? Token { get; init; }
    public string? NewPassword { get; init; }
}
