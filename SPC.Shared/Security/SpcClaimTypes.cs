namespace SPC.Shared.Security;

/// <summary>
/// Claim names carried by the API access token (JWT). Inbound claim mapping is disabled, so these are the names
/// the API and the Web see.
/// </summary>
public static class SpcClaimTypes
{
    public const string UserId = "sub";

    public const string UserName = "name";

    public const string DisplayName = "display_name";

    public const string Role = "role";

    /// <summary>
    /// Present with value "true" only while the user must change the password.
    /// </summary>
    public const string MustChangePassword = "must_change_password";
}
