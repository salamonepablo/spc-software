using System.Globalization;
using SPC.Shared.Security;

namespace SPC.Web.Localization;

/// <summary>
/// UI cultures derived from <see cref="SupportedLanguages.All"/>: adding a language there (plus its
/// <c>SharedResource.&lt;lang&gt;.resx</c>) is all the Web needs, nothing here names a language.
/// </summary>
public static class UiCultures
{
    public static CultureInfo Default { get; } = CultureInfo.GetCultureInfo(SupportedLanguages.Default);

    public static IReadOnlyList<CultureInfo> Supported { get; } =
        SupportedLanguages.All.Select(language => CultureInfo.GetCultureInfo(language)).ToList();

    /// <summary>
    /// Maps a language tag ("en-GB", "pt", "ES-ar") to the first supported culture of the same language, or null.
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

    /// <summary>
    /// Resource name holding the language in its own name ("Language_es-AR" is "Español (Argentina)").
    /// </summary>
    public static string DisplayNameKey(string language) => "Language_" + language;

    /// <summary>
    /// Short label of the header selector ("ES", "EN", "PT").
    /// </summary>
    public static string ShortLabel(string language) =>
        CultureInfo.GetCultureInfo(language).TwoLetterISOLanguageName.ToUpperInvariant();
}
