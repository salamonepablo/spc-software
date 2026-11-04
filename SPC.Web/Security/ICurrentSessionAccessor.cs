namespace SPC.Web.Security;

/// <summary>
/// Resolves the Web session id of the user behind the current API call.
/// </summary>
public interface ICurrentSessionAccessor
{
    ValueTask<string?> GetSessionIdAsync();
}

/// <summary>
/// Reacts when the API session can no longer continue (e.g. sends the user to the login page).
/// </summary>
public interface ISessionExpiredNotifier
{
    void NotifySessionExpired();
}
