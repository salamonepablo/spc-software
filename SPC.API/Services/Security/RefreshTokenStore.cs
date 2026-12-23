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
            await ActiveById(stored.Id).ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAtUtc, now), cancellationToken);
            return new RefreshTokenRotation(RefreshTokenStatus.Invalid, stored.UserId);
        }

        var (replacement, raw) = NewToken(stored.UserId, stored.FamilyId, stored.ExpiresAtUtc, now, clientIp);

        // Atomic claim (S5): only the request whose conditional update still finds the token active may rotate.
        // The claim and the replacement commit together, so a concurrent loser sees the token revoked (0 rows)
        // only once the replacement exists, and its family revocation covers it too.
        await using (var transaction = await _db.Database.BeginTransactionAsync(cancellationToken))
        {
            var claimed = await ActiveById(stored.Id).ExecuteUpdateAsync(s => s
                .SetProperty(t => t.RevokedAtUtc, now)
                .SetProperty(t => t.LastUsedAtUtc, now)
                .SetProperty(t => t.ReplacedById, replacement.Id), cancellationToken);

            if (claimed == 1)
            {
                _db.RefreshTokens.Add(replacement);
                await _db.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                return new RefreshTokenRotation(RefreshTokenStatus.Rotated, stored.UserId, raw);
            }

            await transaction.RollbackAsync(cancellationToken);
        }

        // Lost the race: the token was rotated or revoked after it was read, which is reuse of a spent token.
        await RevokeFamilyByIdAsync(stored.FamilyId, cancellationToken);
        return new RefreshTokenRotation(RefreshTokenStatus.ReuseDetected, stored.UserId);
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

    public Task RevokeFamilyByIdAsync(Guid familyId, CancellationToken cancellationToken = default) =>
        RevokeActiveAsync(_db.RefreshTokens.Where(t => t.FamilyId == familyId), cancellationToken);

    public Task RevokeAllForUserAsync(string userId, CancellationToken cancellationToken = default) =>
        RevokeActiveAsync(_db.RefreshTokens.Where(t => t.UserId == userId), cancellationToken);

    private DateTime UtcNow => _time.GetUtcNow().UtcDateTime;

    // Read without tracking: every state change is a conditional set-based update, never a tracked overwrite.
    private Task<RefreshToken?> FindAsync(string rawToken, CancellationToken cancellationToken)
    {
        var hash = OpaqueToken.Hash(rawToken);
        return _db.RefreshTokens.AsNoTracking().SingleOrDefaultAsync(t => t.TokenHash == hash, cancellationToken);
    }

    private IQueryable<RefreshToken> ActiveById(Guid id) =>
        _db.RefreshTokens.Where(t => t.Id == id && t.RevokedAtUtc == null);

    private Task RevokeActiveAsync(IQueryable<RefreshToken> tokens, CancellationToken cancellationToken)
    {
        var now = UtcNow;
        return tokens.Where(t => t.RevokedAtUtc == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAtUtc, now), cancellationToken);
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
