namespace SPC.Web.Services.Auth;

/// <summary>
/// User summary inside an API token response (<c>/api/auth/*</c>).
/// </summary>
public sealed class AuthUserDto
{
    public string Id { get; set; } = string.Empty;
    public string UserName { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public List<string> Roles { get; set; } = [];
    public string? PreferredLanguage { get; set; }
}

/// <summary>
/// Token pair returned by login, 2FA, recovery, refresh and change-password.
/// </summary>
public sealed class AuthTokensDto
{
    public string AccessToken { get; set; } = string.Empty;
    public DateTime AccessTokenExpiresAtUtc { get; set; }
    public string RefreshToken { get; set; } = string.Empty;
    public bool MustChangePassword { get; set; }
    public AuthUserDto User { get; set; } = new();
    public string? DeviceToken { get; set; }
}

/// <summary>
/// Outcome of an anonymous or self-service auth call: tokens, a pending 2FA challenge, or the API error text.
/// </summary>
public sealed class AuthApiResult
{
    public AuthTokensDto? Tokens { get; init; }
    public string? TwoFactorToken { get; init; }
    public bool RequiresTwoFactor => TwoFactorToken is not null;
    public int StatusCode { get; init; }
    public string? Error { get; init; }
    public IReadOnlyList<string> Errors { get; init; } = [];

    /// <summary>
    /// The API could not be reached or answered with a server error.
    /// </summary>
    public bool Unavailable { get; init; }
}

public sealed class CurrentUserDto
{
    public string Id { get; set; } = string.Empty;
    public string UserName { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public List<string> Roles { get; set; } = [];
    public bool MustChangePassword { get; set; }
    public bool TwoFactorEnabled { get; set; }
    public string? PreferredLanguage { get; set; }
}

public sealed class TwoFactorSetupDto
{
    public string SharedKey { get; set; } = string.Empty;
    public string AuthenticatorUri { get; set; } = string.Empty;
}

public sealed class RecoveryCodesDto
{
    public List<string> RecoveryCodes { get; set; } = [];
}

/// <summary>
/// API error body <c>{error, errors?}</c>.
/// </summary>
public sealed class ApiErrorBodyDto
{
    public string? Error { get; set; }
    public List<string>? Errors { get; set; }
}
