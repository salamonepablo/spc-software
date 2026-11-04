using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SPC.API.Data.Identity;

namespace SPC.API.Services.Security;

public interface ITwoFactorChallengeStore
{
    /// <summary>
    /// Creates a short-lived challenge bound to the user after the password step; returns the raw token.
    /// </summary>
    Task<string> CreateAsync(string userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns the user id of an active (not expired, not consumed) challenge, or null.
    /// </summary>
    Task<string?> FindActiveUserIdAsync(string? rawToken, CancellationToken cancellationToken = default);

    /// <summary>
    /// Marks the challenge as used so it cannot be exchanged again.
    /// </summary>
    Task ConsumeAsync(string rawToken, CancellationToken cancellationToken = default);
}

public class TwoFactorChallengeStore : ITwoFactorChallengeStore
{
    private readonly SPCIdentityDbContext _db;
    private readonly JwtOptions _options;
    private readonly TimeProvider _time;

    public TwoFactorChallengeStore(SPCIdentityDbContext db, IOptions<JwtOptions> options, TimeProvider time)
    {
        _db = db;
        _options = options.Value;
        _time = time;
    }

    public async Task<string> CreateAsync(string userId, CancellationToken cancellationToken = default)
    {
        var now = UtcNow;
        var raw = OpaqueToken.Create();
        _db.TwoFactorChallenges.Add(new TwoFactorChallenge
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            TokenHash = OpaqueToken.Hash(raw),
            CreatedAtUtc = now,
            ExpiresAtUtc = now.AddMinutes(_options.TwoFactorChallengeMinutes)
        });
        await _db.SaveChangesAsync(cancellationToken);
        return raw;
    }

    public async Task<string?> FindActiveUserIdAsync(string? rawToken, CancellationToken cancellationToken = default)
    {
        var challenge = await FindActiveAsync(rawToken, cancellationToken);
        return challenge?.UserId;
    }

    public async Task ConsumeAsync(string rawToken, CancellationToken cancellationToken = default)
    {
        var challenge = await FindActiveAsync(rawToken, cancellationToken);
        if (challenge is null)
        {
            return;
        }

        challenge.ConsumedAtUtc = UtcNow;
        await _db.SaveChangesAsync(cancellationToken);
    }

    private DateTime UtcNow => _time.GetUtcNow().UtcDateTime;

    private Task<TwoFactorChallenge?> FindActiveAsync(string? rawToken, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(rawToken))
        {
            return Task.FromResult<TwoFactorChallenge?>(null);
        }

        var hash = OpaqueToken.Hash(rawToken);
        var now = UtcNow;
        return _db.TwoFactorChallenges.SingleOrDefaultAsync(
            c => c.TokenHash == hash && c.ConsumedAtUtc == null && c.ExpiresAtUtc > now,
            cancellationToken);
    }
}
