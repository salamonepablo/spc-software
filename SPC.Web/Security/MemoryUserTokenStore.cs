using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace SPC.Web.Security;

/// <summary>
/// <see cref="IMemoryCache"/>-backed token store: entries slide with the idle timeout and are capped by the
/// absolute session length. A Web restart empties it, which signs every user out.
/// </summary>
public sealed class MemoryUserTokenStore(IMemoryCache cache, IOptions<WebSessionOptions> options) : IUserTokenStore
{
    private readonly WebSessionOptions _options = options.Value;

    public Task<UserSessionTokens?> GetAsync(string sessionId, CancellationToken cancellationToken = default) =>
        Task.FromResult(cache.TryGetValue(Key(sessionId), out UserSessionTokens? tokens) ? tokens : null);

    public Task SetAsync(string sessionId, UserSessionTokens tokens, CancellationToken cancellationToken = default)
    {
        cache.Set(Key(sessionId), tokens, new MemoryCacheEntryOptions
        {
            SlidingExpiration = TimeSpan.FromHours(_options.IdleHours),
            AbsoluteExpirationRelativeToNow = TimeSpan.FromDays(_options.AbsoluteDays)
        });
        return Task.CompletedTask;
    }

    public Task RemoveAsync(string sessionId, CancellationToken cancellationToken = default)
    {
        cache.Remove(Key(sessionId));
        return Task.CompletedTask;
    }

    private static string Key(string sessionId) => "spc-session-tokens:" + sessionId;
}
