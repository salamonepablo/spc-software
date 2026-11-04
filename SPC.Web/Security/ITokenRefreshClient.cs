namespace SPC.Web.Security;

/// <summary>
/// Exchanges a refresh token for a new token pair at the API (<c>/api/auth/refresh</c>).
/// </summary>
public interface ITokenRefreshClient
{
    Task<TokenRefreshResult> RefreshAsync(string refreshToken, string? clientIp, CancellationToken cancellationToken);
}

public enum TokenRefreshStatus
{
    Succeeded,

    /// <summary>
    /// The API rejected the refresh token (expired, revoked, reused or user disabled): the session is over.
    /// </summary>
    Rejected,

    /// <summary>
    /// The API could not be reached or failed; the session is kept and the call fails on its own.
    /// </summary>
    Unavailable
}

public sealed record TokenRefreshResult(TokenRefreshStatus Status, UserSessionTokens? Tokens)
{
    public static TokenRefreshResult Success(UserSessionTokens tokens) => new(TokenRefreshStatus.Succeeded, tokens);

    public static TokenRefreshResult Rejected() => new(TokenRefreshStatus.Rejected, null);

    public static TokenRefreshResult Unavailable() => new(TokenRefreshStatus.Unavailable, null);
}
