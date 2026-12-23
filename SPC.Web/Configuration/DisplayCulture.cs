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

    /// <summary>Every UI culture, built from <see cref="SupportedLanguages.All"/>.</summary>
    public static IReadOnlyList<CultureInfo> Supported => SPC.Web.Localization.UiCultures.Supported;

    public static void Configure()
    {
        CultureInfo.DefaultThreadCurrentCulture = Culture;
        CultureInfo.DefaultThreadCurrentUICulture = Culture;
    }

    /// <summary>
    /// Maps a language tag ("en-GB", "es", "EN-us") to the supported culture of the same language, or null.
    /// </summary>
    public static CultureInfo? Match(string? tag) => SPC.Web.Localization.UiCultures.Match(tag);
}
