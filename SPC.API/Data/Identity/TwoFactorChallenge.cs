namespace SPC.API.Data.Identity;

/// <summary>
/// Short-lived, single-use proof that the password step succeeded, exchanged for tokens with a 2FA or recovery code.
/// Only the SHA-256 hash of the opaque value is stored.
/// </summary>
public class TwoFactorChallenge
{
    public Guid Id { get; set; }

    public string UserId { get; set; } = string.Empty;

    public string TokenHash { get; set; } = string.Empty;

    public DateTime CreatedAtUtc { get; set; }

    public DateTime ExpiresAtUtc { get; set; }

    public DateTime? ConsumedAtUtc { get; set; }
}
