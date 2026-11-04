namespace SPC.Web.Security;

/// <summary>
/// Server-side store of API tokens keyed by the random session id carried by the auth cookie.
/// The in-memory implementation can be replaced by a distributed one when the Web runs on several nodes.
/// </summary>
public interface IUserTokenStore
{
    Task<UserSessionTokens?> GetAsync(string sessionId, CancellationToken cancellationToken = default);

    Task SetAsync(string sessionId, UserSessionTokens tokens, CancellationToken cancellationToken = default);

    Task RemoveAsync(string sessionId, CancellationToken cancellationToken = default);
}
