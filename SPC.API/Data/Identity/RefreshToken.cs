namespace SPC.API.Data.Identity;

/// <summary>
/// Rotating refresh token (S5). Only the SHA-256 hash of the opaque value is stored.
/// Tokens issued from one login share a <see cref="FamilyId"/> so reuse of a rotated token can revoke the whole session.
/// </summary>
public class RefreshToken
{
    public Guid Id { get; set; }

    public string UserId { get; set; } = string.Empty;

    public Guid FamilyId { get; set; }

    public string TokenHash { get; set; } = string.Empty;

    public DateTime CreatedAtUtc { get; set; }

    /// <summary>
    /// Absolute expiry of the session, inherited by every rotated token of the family.
    /// </summary>
    public DateTime ExpiresAtUtc { get; set; }

    /// <summary>
    /// Start of the idle window (creation or last use).
    /// </summary>
    public DateTime LastUsedAtUtc { get; set; }

    public DateTime? RevokedAtUtc { get; set; }

    public Guid? ReplacedById { get; set; }

    public string? CreatedByIp { get; set; }
}
