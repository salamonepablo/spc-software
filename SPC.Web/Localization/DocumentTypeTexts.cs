using System.Globalization;
using System.Resources;

namespace SPC.Web.Localization;

/// <summary>
/// Names documents in the user's language from the stable document type code (and the structured parts) the API sends
/// next to its Spanish description. Unknown or missing codes fall back to the text of the API.
/// </summary>
public static class DocumentTypeTexts
{
    private static readonly ResourceManager Texts = new("SPC.Web.Resources.DocumentTypesResource", typeof(DocumentTypesResource).Assembly);

    /// <summary>
    /// "Invoice A 0002-00009992", "Quote 142303", "Payment 55"... in <paramref name="culture"/> (the current UI culture
    /// when null); the fallback when the code is not known.
    /// </summary>
    public static string Describe(string? code, string? letter, int? pointOfSale, long number, string fallback, CultureInfo? culture = null)
    {
        var name = Name(code, culture);
        if (name is null)
            return fallback;

        var parts = new List<string> { name };
        if (!string.IsNullOrWhiteSpace(letter))
            parts.Add(letter!);
        parts.Add(pointOfSale.HasValue
            ? string.Create(CultureInfo.InvariantCulture, $"{pointOfSale.Value:D4}-{number:D8}")
            : number.ToString(CultureInfo.InvariantCulture));
        return string.Join(' ', parts);
    }

    /// <summary>Name of a document type code, or null when the code is not known.</summary>
    public static string? Name(string? code, CultureInfo? culture = null) =>
        string.IsNullOrWhiteSpace(code) ? null : Get($"DocType_{code}", culture);

    /// <summary>Name of a current account movement type by its short code (PR, PG, FA...); the API label when unknown.</summary>
    public static string? MovementLabel(string? shortCode, string? fallback, CultureInfo? culture = null) =>
        string.IsNullOrWhiteSpace(shortCode) ? fallback : Get($"Movement_{shortCode.Trim().ToUpperInvariant()}", culture) ?? fallback;

    /// <summary>
    /// Title of a current account badge. A descriptive tooltip sent by the API is kept as is. When the tooltip is only
    /// the plain name of the movement type (the API sends the English name, or the Spanish label itself), it follows the
    /// user's language like the label; the translated label is also used when the API sends no tooltip.
    /// </summary>
    public static string? MovementTooltip(string? shortCode, string? tooltip, string? label, CultureInfo? culture = null)
    {
        var translated = MovementLabel(shortCode, label, culture);
        if (string.IsNullOrWhiteSpace(tooltip) || IsPlainName(shortCode, tooltip, label))
            return translated;
        return tooltip;
    }

    private static bool IsPlainName(string? shortCode, string tooltip, string? label)
    {
        var text = tooltip.Trim();
        if (string.Equals(text, label?.Trim(), StringComparison.OrdinalIgnoreCase))
            return true;
        if (string.IsNullOrWhiteSpace(shortCode))
            return false;

        var key = $"Movement_{shortCode.Trim().ToUpperInvariant()}";
        return new[] { "es-AR", "en-US" }.Any(name =>
            string.Equals(Get(key, CultureInfo.GetCultureInfo(name)), text, StringComparison.OrdinalIgnoreCase));
    }

    private static string? Get(string key, CultureInfo? culture) =>
        Texts.GetString(key, culture ?? CultureInfo.CurrentUICulture);
}
