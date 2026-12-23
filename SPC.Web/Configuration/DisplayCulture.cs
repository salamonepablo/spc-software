using System.Globalization;
using SPC.Shared.Security;

namespace SPC.Web.Configuration;

/// <summary>
/// Cultures of the UI (i18n): es-AR is the default, en-US the alternative. The per-request culture comes from
/// request localization (<see cref="SPC.Web.Localization.RequestLocalizationExtensions"/>); <see cref="Configure"/> only
/// sets the fallback for threads outside a request.
/// </summary>
public static class DisplayCulture
{
    public static CultureInfo Culture { get; } = CultureInfo.GetCultureInfo(SupportedLanguages.SpanishArgentina);

    public static CultureInfo English { get; } = CultureInfo.GetCultureInfo(SupportedLanguages.EnglishUnitedStates);

    public static IReadOnlyList<CultureInfo> Supported { get; } = [Culture, English];

    public static void Configure()
    {
        CultureInfo.DefaultThreadCurrentCulture = Culture;
        CultureInfo.DefaultThreadCurrentUICulture = Culture;
    }

    /// <summary>
    /// Maps a language tag ("en-GB", "es", "EN-us") to the supported culture of the same language, or null.
    /// </summary>
    public static CultureInfo? Match(string? tag)
    {
        if (string.IsNullOrWhiteSpace(tag))
        {
            return null;
        }

        var primary = tag.Trim().Split('-', '_')[0];
        return Supported.FirstOrDefault(culture =>
            string.Equals(culture.TwoLetterISOLanguageName, primary, StringComparison.OrdinalIgnoreCase));
    }
}
