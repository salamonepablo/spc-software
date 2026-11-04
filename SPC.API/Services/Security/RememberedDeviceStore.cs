using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SPC.API.Data.Identity;

namespace SPC.API.Services.Security;

public interface IRememberedDeviceStore
{
    /// <summary>
    /// Remembers a device for the user after a successful 2FA step and returns the raw device token.
    /// </summary>
    Task<string> CreateAsync(string userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// True when the token was issued to this user, is not revoked and has not expired. Records the use.
    /// </summary>
    Task<bool> IsValidAsync(string userId, string? rawToken, CancellationToken cancellationToken = default);

    /// <summary>
    /// Revokes every remembered device of the user (2FA disabled, admin 2FA reset).
    /// </summary>
    Task RevokeAllForUserAsync(string userId, CancellationToken cancellationToken = default);
}

public class RememberedDeviceStore : IRememberedDeviceStore
{
    private readonly SPCIdentityDbContext _db;
    private readonly JwtOptions _options;
    private readonly TimeProvider _time;

    public RememberedDeviceStore(SPCIdentityDbContext db, IOptions<JwtOptions> options, TimeProvider time)
    {
        _db = db;
        _options = options.Value;
        _time = time;
    }

    public async Task<string> CreateAsync(string userId, CancellationToken cancellationToken = default)
    {
        var now = UtcNow;
        var raw = OpaqueToken.Create();
        _db.RememberedDevices.Add(new RememberedDevice
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            TokenHash = OpaqueToken.Hash(raw),
            CreatedAtUtc = now,
            ExpiresAtUtc = now.AddDays(_options.RememberedDeviceDays)
        });
        await _db.SaveChangesAsync(cancellationToken);
        return raw;
    }

    public async Task<bool> IsValidAsync(string userId, string? rawToken, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(rawToken))
        {
            return false;
        }

        var hash = OpaqueToken.Hash(rawToken);
        var now = UtcNow;
        var device = await _db.RememberedDevices.SingleOrDefaultAsync(
            d => d.TokenHash == hash && d.UserId == userId && d.RevokedAtUtc == null && d.ExpiresAtUtc > now,
            cancellationToken);
        if (device is null)
        {
            return false;
        }

        device.LastUsedAtUtc = now;
        await _db.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task RevokeAllForUserAsync(string userId, CancellationToken cancellationToken = default)
    {
        var active = await _db.RememberedDevices
            .Where(d => d.UserId == userId && d.RevokedAtUtc == null)
            .ToListAsync(cancellationToken);
        if (active.Count == 0)
        {
            return;
        }

        var now = UtcNow;
        foreach (var device in active)
        {
            device.RevokedAtUtc = now;
        }
        await _db.SaveChangesAsync(cancellationToken);
    }

    private DateTime UtcNow => _time.GetUtcNow().UtcDateTime;
}
