using Microsoft.Extensions.Localization;
using SPC.Shared.Security;
using SPC.Web.Services.Auth;

namespace SPC.Web.Localization;

/// <summary>
/// Shows API errors in the user's language: the API sends a stable code (<see cref="AuthErrorCodes"/>), the Web looks
/// up the resource <c>ApiError_&lt;code with dots as underscores&gt;</c> (Spanish = the API text) and formats it with the
/// error's parameter. A missing or unknown code shows the API's own text.
/// </summary>
public static class ApiErrorTexts
{
    /// <summary>
    /// Resource name of a code ("auth.password_too_short" is "ApiError_auth_password_too_short").
    /// </summary>
    public static string ResourceKey(string code) => "ApiError_" + code.Replace('.', '_');

    /// <summary>
    /// Headline and list items in one line, the way the Web always showed them ("headline: item item").
    /// </summary>
    public static string Message(IStringLocalizer localizer, ApiError? error, string? fallbackText)
    {
        if (error is null)
        {
            return string.IsNullOrWhiteSpace(fallbackText) ? Unexpected(localizer) : fallbackText;
        }

        var headline = Headline(localizer, error);
        var items = Items(localizer, error);
        return items.Count == 0 ? headline : $"{headline}: {string.Join(" ", items)}";
    }

    public static string Headline(IStringLocalizer localizer, ApiError error) =>
        Lookup(localizer, error.Code, null) ?? error.Text;

    public static IReadOnlyList<string> Items(IStringLocalizer localizer, ApiError error) =>
        error.Items.Select(item => Lookup(localizer, item.Code, item.Parameter) ?? item.Text).ToList();

    public static string Unexpected(IStringLocalizer localizer) =>
        Lookup(localizer, AuthErrorCodes.Unexpected, null) ?? ApiResponseReader.UnexpectedError;

    private static string? Lookup(IStringLocalizer localizer, string? code, int? parameter)
    {
        if (string.IsNullOrWhiteSpace(code))
        {
            return null;
        }

        var text = parameter is { } value ? localizer[ResourceKey(code), value] : localizer[ResourceKey(code)];
        return text.ResourceNotFound ? null : text.Value;
    }
}
