namespace EasyFrete.Api.Services.Email;

public interface IPasswordResetEmailSender
{
    bool IsConfigured { get; }

    Task SendPasswordResetEmailAsync(
        string toEmail,
        string toName,
        string resetUrl,
        int expiresInMinutes,
        CancellationToken ct);
}
