namespace SPC.Web.Services.Auth;

/// <summary>
/// Calls the API auth endpoints that run outside a bearer-forwarding context: login steps, change password and
/// logout (the caller passes the access token explicitly). <c>clientIp</c> is sent as <c>X-Forwarded-For</c>.
/// </summary>
public interface IAuthApiClient
{
    Task<AuthApiResult> LoginAsync(string userName, string password, string? deviceToken, string? clientIp, CancellationToken cancellationToken);

    Task<AuthApiResult> LoginWithTwoFactorAsync(string twoFactorToken, string code, bool rememberDevice, string? clientIp, CancellationToken cancellationToken);

    Task<AuthApiResult> LoginWithRecoveryCodeAsync(string twoFactorToken, string recoveryCode, string? clientIp, CancellationToken cancellationToken);

    Task<AuthApiResult> ChangePasswordAsync(string accessToken, string currentPassword, string newPassword, string? clientIp, CancellationToken cancellationToken);

    Task LogoutAsync(string accessToken, string refreshToken, CancellationToken cancellationToken);

    /// <summary>
    /// Stores the preferred UI language of the user the token belongs to (best effort: false when the API refused or was unreachable).
    /// </summary>
    Task<bool> SetPreferredLanguageAsync(string accessToken, string language, string? clientIp, CancellationToken cancellationToken);
}
