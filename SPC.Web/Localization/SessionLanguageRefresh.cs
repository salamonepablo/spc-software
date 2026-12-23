using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.Extensions.Caching.Memory;
using SPC.Shared.Security;
using SPC.Web.Security;
using SPC.Web.Services.Auth;

namespace SPC.Web.Localization;

/// <summary>
/// Puts the language of the user into the session cookie (claim <see cref="WebClaimTypes.Language"/>) and the culture
/// cookie. Shared by the language endpoints and the periodic refresh, so both keep the same shape.
/// </summary>
public static class LanguageClaim
{
    public static async Task ApplyAsync(HttpContext http, string? language)
    {
        var authentication = await http.AuthenticateAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        if (authentication.Principal is { } principal)
        {
            var claims = principal.Claims.Where(claim => claim.Type != WebClaimTypes.Language).ToList();
            if (language is not null)
            {
                claims.Add(new Claim(WebClaimTypes.Language, language));
            }

            var renewed = new ClaimsPrincipal(new ClaimsIdentity(
                claims, CookieAuthenticationDefaults.AuthenticationScheme, SpcClaimTypes.UserName, SpcClaimTypes.Role));
            await http.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, renewed, authentication.Properties);
            http.User = renewed;
        }

        CultureCookie.Write(http, language, CultureCookie.IsSecure(http));
    }
}

/// <summary>
/// Remembers, per Web session, when the stored language was last compared with the API, so a language changed on
/// another device is picked up without asking the API on every page load. Configuration
/// <c>Localization:LanguageRefreshSeconds</c> (default 300; 0 checks on every full page load).
/// </summary>
public sealed class SessionLanguageChecks(IMemoryCache cache, IConfiguration configuration)
{
    public const string RefreshSecondsSetting = "Localization:LanguageRefreshSeconds";

    private readonly TimeSpan _interval = TimeSpan.FromSeconds(Math.Max(0, configuration.GetValue(RefreshSecondsSetting, 300)));

    public bool IsDue(string sessionId) => _interval == TimeSpan.Zero || !cache.TryGetValue(Key(sessionId), out _);

    public void MarkChecked(string sessionId)
    {
        if (_interval > TimeSpan.Zero)
        {
            cache.Set(Key(sessionId), true, _interval);
        }
    }

    private static string Key(string sessionId) => "spc-session-language-check:" + sessionId;
}

/// <summary>
/// Keeps the language claim fresh (review advisory R3-claim-stale-across-devices): on full page loads (GET) of a
/// signed-in user, at most once per <see cref="SessionLanguageChecks"/> interval, reads the current user from the API
/// and, when the stored language differs from the claim, re-issues the session cookie and the culture cookie before
/// the request culture is resolved. Never runs inside the interactive circuit (the cookie cannot change there).
/// </summary>
public sealed class SessionLanguageRefreshMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext http)
    {
        if (HttpMethods.IsGet(http.Request.Method)
            && !http.Request.Path.StartsWithSegments("/_blazor")
            && !http.Request.Path.StartsWithSegments("/account/language")
            && CurrentSessionAccessor.SessionId(http.User) is { } sessionId
            && http.RequestServices.GetRequiredService<SessionLanguageChecks>() is { } checks
            && checks.IsDue(sessionId))
        {
            checks.MarkChecked(sessionId);
            var current = await http.RequestServices.GetRequiredService<IAccountApi>()
                .GetCurrentUserAsync(http.RequestAborted);
            if (current.IsSuccess && current.Value is { } user)
            {
                var stored = SupportedLanguages.TryNormalize(user.PreferredLanguage, out var canonical) ? canonical : null;
                var claim = http.User.FindFirst(WebClaimTypes.Language)?.Value;
                if (!string.Equals(stored, claim, StringComparison.Ordinal))
                {
                    await LanguageClaim.ApplyAsync(http, stored);
                }
            }
        }

        await next(http);
    }
}
