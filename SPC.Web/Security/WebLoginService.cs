using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Localization;
using Microsoft.Extensions.Options;
using SPC.Shared.Security;
using SPC.Web.Localization;
using SPC.Web.Services.Auth;

namespace SPC.Web.Security;

/// <summary>
/// Result of a login/change-password step: where to go next, or the message to show on the form.
/// </summary>
public sealed record LoginOutcome(
    bool Succeeded, string? RedirectUrl, string? Error, IReadOnlyList<string> Errors, ApiError? Detail = null)
{
    public static LoginOutcome Redirect(string url) => new(true, url, null, []);

    public static LoginOutcome Failed(string error, IReadOnlyList<string>? errors = null, ApiError? detail = null) =>
        new(false, null, error, errors ?? [], detail);
}

/// <summary>
/// Web side of the sign-in flow (S3, S5): calls the API auth endpoints, keeps the tokens server-side, issues the
/// cookie (user id, user name, display name, roles, must_change_password and a random session id; never tokens),
/// carries the 2FA challenge in a short-lived protected cookie and the remembered device in <c>spc_device</c>.
/// </summary>
public sealed class WebLoginService(
    IAuthApiClient authApi,
    IUserTokenStore tokenStore,
    ISessionTokenService sessionTokens,
    IDataProtectionProvider dataProtection,
    IOptions<WebSessionOptions> options,
    IWebHostEnvironment environment,
    ILogger<WebLoginService> logger)
{
    public const string InvalidCredentialsMessage = "Usuario o contraseña incorrectos";
    public const string UnavailableMessage = "No se pudo conectar con el servidor. Intente nuevamente.";
    public const string ChallengeExpiredMessage = "La verificación expiró. Ingrese nuevamente usuario y contraseña.";
    public const string TooManyAttemptsMessage = "Demasiados intentos. Espere un minuto y vuelva a intentar.";
    public const string ChangePasswordPath = "/account/change-password";
    public const string LoginPath = "/login";
    public const string TwoFactorPath = "/login/2fa";

    private static readonly TimeSpan ChallengeLifetime = TimeSpan.FromMinutes(5);

    /// <summary>
    /// Upper bound of the API revoke during logout; the cookie is cleared even when it elapses.
    /// </summary>
    public static readonly TimeSpan ApiRevokeTimeout = TimeSpan.FromSeconds(8);

    public async Task<LoginOutcome> PasswordSignInAsync(
        HttpContext http, string userName, string password, string? returnUrl, CancellationToken cancellationToken)
    {
        http.Request.Cookies.TryGetValue(WebCookies.RememberedDevice, out var deviceToken);
        var result = await authApi.LoginAsync(userName.Trim(), password, string.IsNullOrWhiteSpace(deviceToken) ? null : deviceToken,
            ClientIp(http), cancellationToken);

        if (result.RequiresTwoFactor)
        {
            WriteChallenge(http, new PendingChallenge(result.TwoFactorToken!, LocalReturnUrl.Sanitize(returnUrl)));
            return LoginOutcome.Redirect(TwoFactorPath);
        }

        return result.Tokens is { } tokens
            ? await CompleteSignInAsync(http, tokens, returnUrl)
            : Failure(result, AuthErrorCodes.InvalidCredentials, InvalidCredentialsMessage);
    }

    public bool HasPendingChallenge(HttpContext http) => ReadChallenge(http) is not null;

    public Task<LoginOutcome> TwoFactorSignInAsync(HttpContext http, string code, bool rememberDevice, CancellationToken cancellationToken) =>
        CompleteChallengeAsync(http, challenge =>
            authApi.LoginWithTwoFactorAsync(challenge.TwoFactorToken, Normalize(code), rememberDevice, ClientIp(http), cancellationToken));

    public Task<LoginOutcome> RecoveryCodeSignInAsync(HttpContext http, string recoveryCode, CancellationToken cancellationToken) =>
        CompleteChallengeAsync(http, challenge =>
            authApi.LoginWithRecoveryCodeAsync(challenge.TwoFactorToken, recoveryCode.Trim(), ClientIp(http), cancellationToken));

    public async Task<LoginOutcome> ChangePasswordAsync(
        HttpContext http, string currentPassword, string newPassword, CancellationToken cancellationToken)
    {
        var sessionId = CurrentSessionAccessor.SessionId(http.User);
        var accessToken = sessionId is null ? null : await sessionTokens.GetAccessTokenAsync(sessionId, cancellationToken);
        if (accessToken is null)
        {
            return LoginOutcome.Redirect(LoginPath);
        }

        var result = await authApi.ChangePasswordAsync(accessToken, currentPassword, newPassword, ClientIp(http), cancellationToken);
        if (result.Tokens is not { } tokens)
        {
            return Failure(result, AuthErrorCodes.PasswordChangeFailed, "No se pudo cambiar la contraseña");
        }

        // The API revoked every previous refresh token; replace the session with the new pair and fresh claims.
        await sessionTokens.InvalidateAsync(sessionId!, cancellationToken);
        return await CompleteSignInAsync(http, tokens, LocalReturnUrl.Default);
    }

    /// <summary>
    /// Revokes the API session, ends the server-side session and clears the cookie. Deliberately ignores the
    /// request-abort token: a browser that aborts the POST (double click, navigation) must not leave the refresh
    /// token active. The API call is bounded by <see cref="ApiRevokeTimeout"/> instead.
    /// </summary>
    public async Task SignOutAsync(HttpContext http, CancellationToken requestAborted)
    {
        if (CurrentSessionAccessor.SessionId(http.User) is { } sessionId)
        {
            using (var revokeTimeout = new CancellationTokenSource(ApiRevokeTimeout))
            {
                await RevokeApiSessionAsync(sessionId, revokeTimeout.Token);
            }

            await sessionTokens.InvalidateAsync(sessionId, CancellationToken.None);
        }

        DeleteChallenge(http);
        // spc_device is kept on purpose: a remembered device survives logout.
        await http.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
    }

    private async Task<LoginOutcome> CompleteChallengeAsync(HttpContext http, Func<PendingChallenge, Task<AuthApiResult>> verify)
    {
        var challenge = ReadChallenge(http);
        if (challenge is null)
        {
            return LoginOutcome.Failed(ChallengeExpiredMessage, detail: ApiError.Of(AuthErrorCodes.ChallengeExpired, ChallengeExpiredMessage));
        }

        var result = await verify(challenge);
        if (result.Tokens is not { } tokens)
        {
            return Failure(result, AuthErrorCodes.InvalidCredentials, InvalidCredentialsMessage);
        }

        DeleteChallenge(http);
        return await CompleteSignInAsync(http, tokens, challenge.ReturnUrl);
    }

    private async Task<LoginOutcome> CompleteSignInAsync(HttpContext http, AuthTokensDto tokens, string? returnUrl)
    {
        if (CurrentSessionAccessor.SessionId(http.User) is { } previousSession)
        {
            await sessionTokens.InvalidateAsync(previousSession);
        }

        var sessionId = NewSessionId();
        await tokenStore.SetAsync(sessionId, new UserSessionTokens(tokens.AccessToken, tokens.AccessTokenExpiresAtUtc, tokens.RefreshToken));

        var pickedLanguage = await StorePickedLanguageAsPreferenceAsync(http, tokens);
        var principal = CreatePrincipal(tokens, sessionId);
        await http.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, principal,
            new AuthenticationProperties { IsPersistent = false, AllowRefresh = true });
        http.User = principal;

        if (SupportedLanguages.TryNormalize(tokens.User.PreferredLanguage, out var language))
        {
            // Keeps the language on the login page after logout and on other browsers' first visit to this one.
            CultureCookie.Write(http, language, Secure(http));
        }
        else if (pickedLanguage is not null)
        {
            // Picked on the login page but the API could not store it: keep the choice for this browser.
            CultureCookie.Write(http, pickedLanguage, Secure(http));
        }
        else if (http.Request.Cookies.ContainsKey(CookieRequestCultureProvider.DefaultCookieName))
        {
            // No stored preference: a culture cookie left by a previous user of this browser must not apply.
            CultureCookie.Write(http, null, Secure(http));
        }

        // The language claim was just issued from the API: the next periodic check can wait.
        http.RequestServices.GetService<SessionLanguageChecks>()?.MarkChecked(sessionId);

        if (!string.IsNullOrWhiteSpace(tokens.DeviceToken))
        {
            http.Response.Cookies.Append(WebCookies.RememberedDevice, tokens.DeviceToken, CookieOptions(http,
                TimeSpan.FromDays(options.Value.RememberedDeviceDays), path: "/", SameSiteMode.Lax));
        }

        return LoginOutcome.Redirect(tokens.MustChangePassword ? ChangePasswordPath : LocalReturnUrl.Sanitize(returnUrl));
    }

    /// <summary>
    /// Reads the language picked on the login page (marker cookie of <c>POST /language</c>) and deletes the marker, so
    /// it applies to this sign-in only. Side effect: the response deletes the cookie.
    /// </summary>
    private string? TakePickedLanguage(HttpContext http)
    {
        var picked = PickedLanguageCookie.Read(http);
        if (PickedLanguageCookie.IsPresent(http))
        {
            PickedLanguageCookie.Delete(http, Secure(http));
        }

        return picked;
    }

    /// <summary>
    /// A user without a stored preference who just picked a language on the login page gets that choice saved as the
    /// preference. Side effects: consumes the picked-language marker cookie (<see cref="TakePickedLanguage"/>), calls
    /// the API to store the preference and, when stored, updates <c>tokens.User.PreferredLanguage</c>. Returns the
    /// picked language only when the API could not store it (the culture cookie then keeps it for this browser); null
    /// when saved or nothing was picked. A culture cookie without the marker was not picked in this browser session and
    /// is cleared by the caller.
    /// </summary>
    private async Task<string?> StorePickedLanguageAsPreferenceAsync(HttpContext http, AuthTokensDto tokens)
    {
        var picked = TakePickedLanguage(http);

        if (picked is null || SupportedLanguages.TryNormalize(tokens.User.PreferredLanguage, out _))
        {
            return null;
        }

        if (await authApi.SetPreferredLanguageAsync(tokens.AccessToken, picked, ClientIp(http), http.RequestAborted))
        {
            tokens.User.PreferredLanguage = picked;
            return null;
        }

        return picked;
    }

    private async Task RevokeApiSessionAsync(string sessionId, CancellationToken cancellationToken)
    {
        try
        {
            var accessToken = await sessionTokens.GetAccessTokenAsync(sessionId, cancellationToken);
            var tokens = await tokenStore.GetAsync(sessionId, cancellationToken);
            if (accessToken is not null && tokens is not null)
            {
                await authApi.LogoutAsync(accessToken, tokens.RefreshToken, cancellationToken);
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException)
        {
            logger.LogWarning(ex, "Could not revoke the API session during logout");
        }
    }

    public static ClaimsPrincipal CreatePrincipal(AuthTokensDto tokens, string sessionId)
    {
        var claims = new List<Claim>
        {
            new(SpcClaimTypes.UserId, tokens.User.Id),
            new(SpcClaimTypes.UserName, tokens.User.UserName),
            new(SpcClaimTypes.DisplayName, string.IsNullOrWhiteSpace(tokens.User.DisplayName) ? tokens.User.UserName : tokens.User.DisplayName),
            new(WebClaimTypes.SessionId, sessionId)
        };
        claims.AddRange(tokens.User.Roles.Select(role => new Claim(SpcClaimTypes.Role, role)));
        if (tokens.MustChangePassword)
        {
            claims.Add(new Claim(SpcClaimTypes.MustChangePassword, "true"));
        }

        if (SupportedLanguages.TryNormalize(tokens.User.PreferredLanguage, out var language))
        {
            claims.Add(new Claim(WebClaimTypes.Language, language!));
        }

        return new ClaimsPrincipal(new ClaimsIdentity(
            claims, CookieAuthenticationDefaults.AuthenticationScheme, SpcClaimTypes.UserName, SpcClaimTypes.Role));
    }

    private void WriteChallenge(HttpContext http, PendingChallenge challenge)
    {
        var payload = Protector().Protect(JsonSerializer.Serialize(challenge), ChallengeLifetime);
        http.Response.Cookies.Append(WebCookies.TwoFactorChallenge, payload,
            CookieOptions(http, ChallengeLifetime, path: LoginPath, SameSiteMode.Strict));
    }

    private PendingChallenge? ReadChallenge(HttpContext http)
    {
        if (!http.Request.Cookies.TryGetValue(WebCookies.TwoFactorChallenge, out var payload) || string.IsNullOrEmpty(payload))
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<PendingChallenge>(Protector().Unprotect(payload, out _));
        }
        catch (Exception ex) when (ex is CryptographicException or JsonException)
        {
            return null;
        }
    }

    private void DeleteChallenge(HttpContext http) =>
        http.Response.Cookies.Delete(WebCookies.TwoFactorChallenge, CookieOptions(http, null, path: LoginPath, SameSiteMode.Strict));

    private ITimeLimitedDataProtector Protector() =>
        dataProtection.CreateProtector("SPC.Web.TwoFactorChallenge").ToTimeLimitedDataProtector();

    private CookieOptions CookieOptions(HttpContext http, TimeSpan? maxAge, string path, SameSiteMode sameSite) => new()
    {
        HttpOnly = true,
        Secure = Secure(http),
        SameSite = sameSite,
        Path = path,
        MaxAge = maxAge,
        Expires = maxAge is { } age ? DateTimeOffset.UtcNow.Add(age) : null,
        IsEssential = true
    };

    /// <summary>
    /// A failed step: Web-origin conditions (API unreachable, rate limited) and API errors, each with its code so the page
    /// can translate it; the API text stays as the fallback.
    /// </summary>
    private static LoginOutcome Failure(AuthApiResult result, string fallbackCode, string fallbackText)
    {
        if (result.Unavailable)
        {
            return LoginOutcome.Failed(UnavailableMessage, detail: ApiError.Of(AuthErrorCodes.Unavailable, UnavailableMessage));
        }

        if (result.StatusCode == StatusCodes.Status429TooManyRequests)
        {
            return LoginOutcome.Failed(TooManyAttemptsMessage, detail: ApiError.Of(AuthErrorCodes.TooManyAttempts, TooManyAttemptsMessage));
        }

        if (string.IsNullOrWhiteSpace(result.Error))
        {
            return LoginOutcome.Failed(fallbackText, result.Errors, ApiError.Of(fallbackCode, fallbackText));
        }

        return LoginOutcome.Failed(result.Error, result.Errors, result.Detail);
    }

    private static string Normalize(string code) => new(code.Where(c => !char.IsWhiteSpace(c) && c != '-').ToArray());

    private bool Secure(HttpContext http) => !environment.IsDevelopment() || http.Request.IsHttps;

    private static string NewSessionId() => Base64UrlTextEncoder.Encode(RandomNumberGenerator.GetBytes(32));

    private static string? ClientIp(HttpContext http) => http.Connection.RemoteIpAddress?.ToString();

    private sealed record PendingChallenge(string TwoFactorToken, string ReturnUrl);
}

/// <summary>
/// Cookie names owned by the Web session.
/// </summary>
public static class WebCookies
{
    public const string RememberedDevice = "spc_device";

    public const string TwoFactorChallenge = "spc_2fa";
}
