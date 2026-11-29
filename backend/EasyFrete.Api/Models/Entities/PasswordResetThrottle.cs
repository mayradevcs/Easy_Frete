namespace EasyFrete.Api.Models.Entities;

public class PasswordResetThrottle
{
    public string EmailHash { get; set; } = string.Empty;
    public int AttemptsInWindow { get; set; }
    public DateTime FirstAttemptAt { get; set; }
    public DateTime LastAttemptAt { get; set; }
    public DateTime? LockedUntil { get; set; }
}
