namespace SPC.Migration;

/// <summary>Maps legacy delivery-note status labels to the current semantic properties.</summary>
public static class DeliveryNoteImportMapper
{
    public static (bool IsInvoiced, bool IsVoided) MapStatus(string? legacyInvoiced, string? legacyVoided, bool inferredInvoiced = false)
    {
        return (ParseStatus(legacyInvoiced) || inferredInvoiced, ParseStatus(legacyVoided));
    }

    private static bool ParseStatus(string? value) =>
        value?.Equals("S", StringComparison.OrdinalIgnoreCase) == true ||
        value?.Equals("TRUE", StringComparison.OrdinalIgnoreCase) == true ||
        value == "1";
}

/// <summary>
/// Maps the legacy customer VAT condition and invoice sale condition columns.
/// Lives in this file because the test project links it (the migration project is not part of the solution).
/// </summary>
public static class LegacyConditionImportMapper
{
    public const string TaxConditionColumn = "CondicionIva";
    public const string SalesConditionColumn = "CondicionVenta";
    private const int SalesConditionMaxLength = 50;

    /// <summary>Legacy customer VAT condition code (RI, CF, MO, EX, NR, RN) or null when blank.</summary>
    public static string? ReadTaxConditionCode(IReadOnlyDictionary<string, string> row)
    {
        if (!row.TryGetValue(TaxConditionColumn, out var value) || string.IsNullOrWhiteSpace(value)) return null;
        return value.Trim().ToUpperInvariant();
    }

    /// <summary>Resolves a legacy code to the TaxConditions id; "M" is the alternative Monotributo code.</summary>
    public static int? ResolveTaxConditionId(string? code, IReadOnlyDictionary<string, int> idsByCode)
    {
        if (string.IsNullOrWhiteSpace(code)) return null;
        var normalized = code.Trim().ToUpperInvariant();
        if (normalized == "M") normalized = "MO";
        return idsByCode.TryGetValue(normalized, out var id) ? id : null;
    }

    /// <summary>Legacy invoice sale condition text (e.g. "2 - Cuenta Corriente") or null when blank.</summary>
    public static string? ReadSalesCondition(IReadOnlyDictionary<string, string> row)
    {
        if (!row.TryGetValue(SalesConditionColumn, out var value) || string.IsNullOrWhiteSpace(value)) return null;
        var text = value.Trim();
        return text.Length > SalesConditionMaxLength ? text[..SalesConditionMaxLength] : text;
    }
}
