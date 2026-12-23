namespace SPC.Shared.Security;

/// <summary>
/// UI languages a user can choose (i18n): Spanish (Argentina), the default, and English (United States).
/// </summary>
public static class SupportedLanguages
{
    public const string SpanishArgentina = "es-AR";

    public const string EnglishUnitedStates = "en-US";

    public const string Default = SpanishArgentina;

    public static IReadOnlyList<string> All { get; } = [SpanishArgentina, EnglishUnitedStates];

    /// <summary>
    /// Matches a language tag ignoring case and surrounding spaces; returns the canonical spelling.
    /// </summary>
    public static bool TryNormalize(string? value, out string? canonical)
    {
        canonical = All.FirstOrDefault(language => string.Equals(language, value?.Trim(), StringComparison.OrdinalIgnoreCase));
        return canonical is not null;
    }
}
