namespace SPC.API.Contracts.Auth;

public sealed record LoginRequest(string UserName, string Password, string? DeviceToken = null);

public sealed record TwoFactorLoginRequest(string TwoFactorToken, string Code, bool RememberDevice = false);

public sealed record RecoveryCodeLoginRequest(string TwoFactorToken, string RecoveryCode);

public sealed record RefreshTokenRequest(string RefreshToken);

public sealed record LogoutRequest(string RefreshToken);

public sealed record ChangePasswordRequest(string CurrentPassword, string NewPassword);

public sealed record TwoFactorCodeRequest(string Code);

/// <summary>
/// Either the current authenticator code or the account password confirms disabling 2FA.
/// </summary>
public sealed record DisableTwoFactorRequest(string? Code = null, string? Password = null);

public sealed record AuthUserResponse(string Id, string UserName, string DisplayName, IReadOnlyList<string> Roles, string? PreferredLanguage = null);

/// <summary>
/// Successful sign-in: bearer access token plus rotating refresh token. <see cref="DeviceToken"/> is set only when
/// the device was just remembered.
/// </summary>
public sealed record AuthTokensResponse(
    string AccessToken,
    DateTime AccessTokenExpiresAtUtc,
    string RefreshToken,
    bool MustChangePassword,
    AuthUserResponse User,
    string? DeviceToken = null)
{
    public bool RequiresTwoFactor => false;
}

/// <summary>
/// Password accepted but a second factor is required; exchange <see cref="TwoFactorToken"/> at /login/2fa or /login/recovery.
/// </summary>
public sealed record TwoFactorRequiredResponse(string TwoFactorToken)
{
    public bool RequiresTwoFactor => true;
}

public sealed record CurrentUserResponse(
    string Id,
    string UserName,
    string DisplayName,
    IReadOnlyList<string> Roles,
    bool MustChangePassword,
    bool TwoFactorEnabled,
    string? PreferredLanguage = null);

/// <summary>
/// Null or blank clears the preference; otherwise one of <c>SupportedLanguages.All</c>.
/// </summary>
public sealed record SetLanguageRequest(string? Language);

public sealed record TwoFactorSetupResponse(string SharedKey, string AuthenticatorUri);

public sealed record RecoveryCodesResponse(IReadOnlyList<string> RecoveryCodes);

/// <summary>
/// Error body: the Spanish <see cref="Error"/> text and optional <see cref="Errors"/> list (unchanged), plus the stable
/// machine <see cref="Code"/> and, parallel to <see cref="Errors"/>, <see cref="Codes"/> and <see cref="Parameters"/>
/// (the number a parameterized message contains, otherwise null). See <c>SPC.Shared.Security.AuthErrorCodes</c>.
/// </summary>
public sealed record AuthErrorResponse(
    string Error,
    IReadOnlyList<string>? Errors = null,
    string? Code = null,
    IReadOnlyList<string>? Codes = null,
    IReadOnlyList<int?>? Parameters = null);
