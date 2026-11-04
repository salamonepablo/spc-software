using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SPC.API.Data.Identity;

namespace SPC.API.Services.Security;

public enum RefreshTokenStatus
{
    Rotated,
    Invalid,
    ReuseDetected
}

public sealed record RefreshTokenRotation(RefreshTokenStatus Status, string? UserId = null, string? NewToken = null);

public interface IRefreshTokenStore
{
    /// <summary>
    /// Starts a new token family (one login) and returns the raw token.
    /// </summary>
    Task<string> IssueAsync(string userId, string? clientIp, CancellationToken cancellationToken = default);

    /// <summary>
    /// Exchanges a valid token for a new one of the same family. Presenting an already revoked or rotated token
    /// revokes the whole family (theft detection). Idle and absolute expiry are enforced here.
    /// </summary>
    Task<RefreshTokenRotation> RotateAsync(string rawToken, string? clientIp, CancellationToken cancellationToken = default);

    /// <summary>
    /// Revokes the family of the token when it belongs to <paramref name="userId"/>. Unknown tokens are ignored.
    /// </summary>
    Task RevokeFamilyAsync(string rawToken, string userId, CancellationToken cancellationToken = default);

    Task RevokeFamilyByIdAsync(Guid familyId, CancellationToken cancellationToken = default);

    Task RevokeAllForUserAsync(string userId, CancellationToken cancellationToken = default);
}

public class RefreshTokenStore : IRefreshTokenStore
{
    private readonly SPCIdentityDbContext _db;
    private readonly JwtOptions _options;
    private readonly TimeProvider _time;

    public RefreshTokenStore(SPCIdentityDbContext db, IOptions<JwtOptions> options, TimeProvider time)
    {
        _db = db;
        _options = options.Value;
        _time = time;
    }

    public async Task<string> IssueAsync(string userId, string? clientIp, CancellationToken cancellationToken = default)
    {
        var now = UtcNow;
        var (entity, raw) = NewToken(userId, Guid.NewGuid(), now.AddDays(_options.RefreshTokenAbsoluteDays), now, clientIp);
        _db.RefreshTokens.Add(entity);
        await _db.SaveChangesAsync(cancellationToken);
        return raw;
    }

    public async Task<RefreshTokenRotation> RotateAsync(string rawToken, string? clientIp, CancellationToken cancellationToken = default)
    {
        var stored = await FindAsync(rawToken, cancellationToken);
        if (stored is null)
        {
            return new RefreshTokenRotation(RefreshTokenStatus.Invalid);
        }

        if (stored.RevokedAtUtc is not null)
        {
            await RevokeFamilyByIdAsync(stored.FamilyId, cancellationToken);
            return new RefreshTokenRotation(RefreshTokenStatus.ReuseDetected, stored.UserId);
        }

        var now = UtcNow;
        if (now >= stored.ExpiresAtUtc || now >= stored.LastUsedAtUtc.AddHours(_options.RefreshTokenIdleHours))
        {
            stored.RevokedAtUtc = now;
            await _db.SaveChangesAsync(cancellationToken);
            return new RefreshTokenRotation(RefreshTokenStatus.Invalid, stored.UserId);
        }

        var (replacement, raw) = NewToken(stored.UserId, stored.FamilyId, stored.ExpiresAtUtc, now, clientIp);
        stored.RevokedAtUtc = now;
        stored.LastUsedAtUtc = now;
        stored.ReplacedById = replacement.Id;
        _db.RefreshTokens.Add(replacement);
        await _db.SaveChangesAsync(cancellationToken);
        return new RefreshTokenRotation(RefreshTokenStatus.Rotated, stored.UserId, raw);
    }

    public async Task RevokeFamilyAsync(string rawToken, string userId, CancellationToken cancellationToken = default)
    {
        var stored = await FindAsync(rawToken, cancellationToken);
        if (stored is null || stored.UserId != userId)
        {
            return;
        }

        await RevokeFamilyByIdAsync(stored.FamilyId, cancellationToken);
    }

    public async Task RevokeFamilyByIdAsync(Guid familyId, CancellationToken cancellationToken = default)
    {
        var active = await _db.RefreshTokens
            .Where(t => t.FamilyId == familyId && t.RevokedAtUtc == null)
            .ToListAsync(cancellationToken);
        await RevokeAsync(active, cancellationToken);
    }

    public async Task RevokeAllForUserAsync(string userId, CancellationToken cancellationToken = default)
    {
        var active = await _db.RefreshTokens
            .Where(t => t.UserId == userId && t.RevokedAtUtc == null)
            .ToListAsync(cancellationToken);
        await RevokeAsync(active, cancellationToken);
    }

    private DateTime UtcNow => _time.GetUtcNow().UtcDateTime;

    private Task<RefreshToken?> FindAsync(string rawToken, CancellationToken cancellationToken)
    {
        var hash = OpaqueToken.Hash(rawToken);
        return _db.RefreshTokens.SingleOrDefaultAsync(t => t.TokenHash == hash, cancellationToken);
    }

    private async Task RevokeAsync(List<RefreshToken> tokens, CancellationToken cancellationToken)
    {
        if (tokens.Count == 0)
        {
            return;
        }

        var now = UtcNow;
        foreach (var token in tokens)
        {
            token.RevokedAtUtc = now;
        }
        await _db.SaveChangesAsync(cancellationToken);
    }

    private static (RefreshToken Entity, string Raw) NewToken(
        string userId, Guid familyId, DateTime absoluteExpiry, DateTime now, string? clientIp)
    {
        var raw = OpaqueToken.Create();
        var entity = new RefreshToken
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            FamilyId = familyId,
            TokenHash = OpaqueToken.Hash(raw),
            CreatedAtUtc = now,
            LastUsedAtUtc = now,
            ExpiresAtUtc = absoluteExpiry,
            CreatedByIp = clientIp
        };
        return (entity, raw);
    }
}
