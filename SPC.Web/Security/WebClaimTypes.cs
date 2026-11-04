namespace SPC.Web.Security;

/// <summary>
/// Claims added by the Web to the cookie principal on top of <see cref="SPC.Shared.Security.SpcClaimTypes"/>.
/// </summary>
public static class WebClaimTypes
{
    /// <summary>
    /// Random server-side session id; key of the <see cref="IUserTokenStore"/> entry.
    /// </summary>
    public const string SessionId = "spc_session";
}
