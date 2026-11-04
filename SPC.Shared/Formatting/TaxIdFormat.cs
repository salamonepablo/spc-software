namespace SPC.Shared.Formatting;

public static class TaxIdFormat
{
    /// <summary>Formats an 11-digit CUIT as XX-XXXXXXXX-X; other values are returned trimmed.</summary>
    public static string? Format(string? taxId)
    {
        if (string.IsNullOrWhiteSpace(taxId))
            return null;

        var digits = new string(taxId.Where(char.IsDigit).ToArray());
        return digits.Length == 11 ? $"{digits[..2]}-{digits[2..10]}-{digits[10..]}" : taxId.Trim();
    }
}
