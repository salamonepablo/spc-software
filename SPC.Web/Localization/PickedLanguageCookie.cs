using SPC.Shared.Security;

namespace SPC.Web.Localization;

/// <summary>
/// Short-lived marker written by <c>POST /language</c> when an anonymous visitor picks a language (login page). It tells
/// the next sign-in that the culture cookie was chosen in this browser session, so a user without a stored
/// preference keeps that choice as the preference; a culture cookie without the marker (left by a previous user) is
/// still cleared at login.
/// </summary>
public static class PickedLanguageCookie
{
    public const string Name = "spc_lang_pick";

    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(30);

    public static void Write(HttpContext http, string language, bool secure) =>
        http.Response.Cookies.Append(Name, language, Options(secure, Lifetime));

    public static void Delete(HttpContext http, bool secure) =>
        http.Response.Cookies.Delete(Name, Options(secure, null));

    public static bool IsPresent(HttpContext http) => http.Request.Cookies.ContainsKey(Name);

    /// <summary>
    /// The supported language of the marker, or null when there is none or it is not supported.
    /// </summary>
    public static string? Read(HttpContext http) =>
        http.Request.Cookies.TryGetValue(Name, out var value) && SupportedLanguages.TryNormalize(value, out var language)
            ? language
            : null;

    private static CookieOptions Options(bool secure, TimeSpan? maxAge) => new()
    {
        HttpOnly = true,
        Secure = secure,
        SameSite = SameSiteMode.Lax,
        Path = "/",
        MaxAge = maxAge,
        IsEssential = true
    };
}
