namespace EasyFrete.Api.Models.Entities;

public class RefreshToken
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid UserId { get; set; }
    public User? User { get; set; }

    // Only the SHA-256 hash (hex) of the opaque token is persisted, never the plain value.
    public string TokenHash { get; set; } = string.Empty;

    // Session family: every rotated token keeps the FamilyId of the original login.
    public Guid FamilyId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    // Hard ceiling of the session (inherited unchanged across rotations).
    public DateTime ExpiresAt { get; set; }
    public DateTime? RevokedAt { get; set; }
}
