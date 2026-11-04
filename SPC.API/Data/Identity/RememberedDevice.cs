namespace SPC.API.Data.Identity;

/// <summary>
/// "Recordar este equipo" (S3): lets a device skip the 2FA step. Only the SHA-256 hash of the opaque value is stored.
/// </summary>
public class RememberedDevice
{
    public Guid Id { get; set; }

    public string UserId { get; set; } = string.Empty;

    public string TokenHash { get; set; } = string.Empty;

    public DateTime CreatedAtUtc { get; set; }

    public DateTime ExpiresAtUtc { get; set; }

    public DateTime? LastUsedAtUtc { get; set; }

    public DateTime? RevokedAtUtc { get; set; }
}
