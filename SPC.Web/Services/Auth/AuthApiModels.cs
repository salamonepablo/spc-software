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
    /// The API error with its codes, when the API sent a body.
    /// </summary>
    public ApiError? Detail { get; init; }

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
/// API error body <c>{error, errors?, code?, codes?, parameters?}</c>; <c>codes</c> and <c>parameters</c> are parallel to <c>errors</c>.
/// </summary>
public sealed class ApiErrorBodyDto
{
    public string? Error { get; set; }
    public List<string>? Errors { get; set; }
    public string? Code { get; set; }
    public List<string?>? Codes { get; set; }
    public List<int?>? Parameters { get; set; }
}

/// <summary>
/// One item of an error list: the API text, its stable code (when known) and the number a parameterized message holds.
/// </summary>
public sealed record ApiErrorItem(string Text, string? Code, int? Parameter);

/// <summary>
/// An API (or Web-origin) error: the Spanish <see cref="Text"/> and its stable <see cref="Code"/>, which the Web
/// translates through the localizer (see <c>ApiErrorTexts</c>), plus the translatable <see cref="Items"/> of a validation list.
/// </summary>
public sealed record ApiError(string Text, string? Code, IReadOnlyList<ApiErrorItem> Items)
{
    public static ApiError Of(string code, string text) => new(text, code, []);

    /// <summary>The Spanish API text, with the list items appended, as the Web showed errors before codes existed.</summary>
    public string PlainText => Items.Count == 0 ? Text : $"{Text}: {string.Join(" ", Items.Select(item => item.Text))}";

    public static ApiError? From(ApiErrorBodyDto? body)
    {
        if (string.IsNullOrWhiteSpace(body?.Error))
        {
            return null;
        }

        var items = (body.Errors ?? [])
            .Select((text, index) => new ApiErrorItem(
                text,
                body.Codes is { } codes && index < codes.Count ? codes[index] : null,
                body.Parameters is { } parameters && index < parameters.Count ? parameters[index] : null))
            .ToList();
        return new ApiError(body.Error, body.Code, items);
    }
}
