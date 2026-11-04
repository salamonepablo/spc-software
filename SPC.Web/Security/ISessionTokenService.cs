namespace SPC.Web.Security;

/// <summary>
/// Hands out a valid API access token for a Web session, refreshing it when needed.
/// </summary>
public interface ISessionTokenService
{
    /// <summary>
    /// Current access token, refreshed first when it expires within <see cref="SessionTokenService.RefreshThreshold"/>.
    /// Null when the session has no stored tokens or the API rejected the refresh.
    /// </summary>
    Task<string?> GetAccessTokenAsync(string sessionId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Called after the API answered 401 to <paramref name="rejectedAccessToken"/>: refreshes unless another call
    /// already did. Null when the session cannot continue.
    /// </summary>
    Task<string?> RefreshAfterUnauthorizedAsync(string sessionId, string rejectedAccessToken, CancellationToken cancellationToken = default);

    /// <summary>
    /// Ends the session server-side (the cookie is rejected on its next validation).
    /// </summary>
    Task InvalidateAsync(string sessionId, CancellationToken cancellationToken = default);
}
