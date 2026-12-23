using Microsoft.AspNetCore.Diagnostics;

namespace SPC.Web.Localization;

/// <summary>
/// Return URL of the language selector and the "language could not be saved" flag it adds to the page it returns to.
/// </summary>
public static class LanguageReturnUrl
{
    /// <summary>
    /// Query flag set by <c>POST /language</c> when a signed-in user's choice could not be saved through the API.
    /// </summary>
    public const string SaveFailedFlag = "languageSaveFailed";

    /// <summary>
    /// The page the user sees, app-relative with its query string and without <see cref="SaveFailedFlag"/>: on a page
    /// that status code pages re-executed (not found) this is the original request, not the error page path.
    /// </summary>
    public static string ForRequest(HttpContext http)
    {
        var reExecuted = http.Features.Get<IStatusCodeReExecuteFeature>();
        var url = reExecuted is null
            ? $"{http.Request.PathBase}{http.Request.Path}{http.Request.QueryString}"
            : $"{reExecuted.OriginalPathBase}{reExecuted.OriginalPath}{reExecuted.OriginalQueryString}";
        return WithoutFlag(url);
    }

    public static string WithFlag(string url)
    {
        // Pick the separator from the stripped URL: the flag may have been its only query parameter.
        var stripped = WithoutFlag(url);
        return $"{stripped}{(stripped.Contains('?') ? '&' : '?')}{SaveFailedFlag}=1";
    }

    public static string WithoutFlag(string url)
    {
        var separator = url.IndexOf('?');
        if (separator < 0)
        {
            return url.Length == 0 ? "/" : url;
        }

        var kept = url[(separator + 1)..].Split('&', StringSplitOptions.RemoveEmptyEntries)
            .Where(pair => !pair.Split('=')[0].Equals(SaveFailedFlag, StringComparison.OrdinalIgnoreCase))
            .ToList();
        var path = url[..separator];
        return kept.Count == 0 ? path : $"{path}?{string.Join('&', kept)}";
    }

    public static bool HasFlag(HttpContext? http) =>
        http is not null && http.Request.Query.TryGetValue(SaveFailedFlag, out var value) && value == "1";
}
