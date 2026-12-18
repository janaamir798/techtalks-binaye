namespace Binaye.Api.Domain;

/// <summary>
/// Single-use link that lets a resident create an account for one apartment (TDD §4.4).
/// Only the SHA-256 hash of the token is stored, like a password: someone who reads the
/// database still cannot build a working invitation link.
/// </summary>
public class Invitation
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ApartmentId { get; set; }
    public Apartment Apartment { get; set; } = null!;

    public byte[] TokenHash { get; set; } = [];
    public DateTime ExpiresAt { get; set; }
    public DateTime? UsedAt { get; set; }

    public Guid CreatedByUserId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
