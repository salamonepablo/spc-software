using System.Collections.Concurrent;

namespace SPC.Web.Security;

/// <summary>
/// Proactive refresh serialized per session: the API detects reuse of a rotated refresh token and revokes the
/// whole session, so two concurrent refreshes with the same token must never happen (L8).
/// </summary>
public sealed class SessionTokenService(
    IUserTokenStore store,
    ITokenRefreshClient refreshClient,
    TimeProvider time,
    ILogger<SessionTokenService> logger) : ISessionTokenService
{
    public static readonly TimeSpan RefreshThreshold = TimeSpan.FromSeconds(60);

    private readonly ConcurrentDictionary<string, SemaphoreSlim> _gates = new();

    public async Task<string?> GetAccessTokenAsync(string sessionId, CancellationToken cancellationToken = default)
    {
        var tokens = await store.GetAsync(sessionId, cancellationToken);
        if (tokens is null)
        {
            return null;
        }

        if (!NeedsRefresh(tokens))
        {
            return tokens.AccessToken;
        }

        var gate = Gate(sessionId);
        await gate.WaitAsync(cancellationToken);
        try
        {
            // Another call may have refreshed while this one waited.
            tokens = await store.GetAsync(sessionId, cancellationToken);
            if (tokens is null)
            {
                return null;
            }

            return NeedsRefresh(tokens) ? await RefreshCoreAsync(sessionId, tokens, cancellationToken) : tokens.AccessToken;
        }
        finally
        {
            gate.Release();
        }
    }

    public async Task<string?> RefreshAfterUnauthorizedAsync(
        string sessionId, string rejectedAccessToken, CancellationToken cancellationToken = default)
    {
        var gate = Gate(sessionId);
        await gate.WaitAsync(cancellationToken);
        try
        {
            var tokens = await store.GetAsync(sessionId, cancellationToken);
            if (tokens is null)
            {
                return null;
            }

            return tokens.AccessToken != rejectedAccessToken
                ? tokens.AccessToken
                : await RefreshCoreAsync(sessionId, tokens, cancellationToken);
        }
        finally
        {
            gate.Release();
        }
    }

    public async Task InvalidateAsync(string sessionId, CancellationToken cancellationToken = default)
    {
        await store.RemoveAsync(sessionId, cancellationToken);
        _gates.TryRemove(sessionId, out _);
    }

    private async Task<string?> RefreshCoreAsync(string sessionId, UserSessionTokens current, CancellationToken cancellationToken)
    {
        var result = await refreshClient.RefreshAsync(current.RefreshToken, clientIp: null, cancellationToken);
        switch (result.Status)
        {
            case TokenRefreshStatus.Succeeded:
                await store.SetAsync(sessionId, result.Tokens!, cancellationToken);
                return result.Tokens!.AccessToken;
            case TokenRefreshStatus.Rejected:
                logger.LogInformation("API rejected the refresh token; ending the Web session");
                await store.RemoveAsync(sessionId, cancellationToken);
                return null;
            default:
                logger.LogWarning("Token refresh unavailable; keeping the Web session");
                return current.AccessToken;
        }
    }

    private bool NeedsRefresh(UserSessionTokens tokens) =>
        tokens.AccessTokenExpiresAtUtc - time.GetUtcNow().UtcDateTime < RefreshThreshold;

    private SemaphoreSlim Gate(string sessionId) => _gates.GetOrAdd(sessionId, _ => new SemaphoreSlim(1, 1));
}
