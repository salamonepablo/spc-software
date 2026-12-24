using SPC.Shared.Models;

namespace SPC.API.Services;

/// <summary>
/// Shared parsing of receivable document kinds. Descriptions come from <c>ReceivableDocumentParts.Description()</c>.
/// </summary>
public static class ReceivableDocumentFormat
{
    public static bool TryParseKind(string? value, out AllocatableDocumentKind kind)
    {
        kind = default;
        var normalized = value?.Trim();
        if (string.IsNullOrEmpty(normalized) || !char.IsLetter(normalized[0]))
            return false;

        return Enum.TryParse(normalized, ignoreCase: true, out kind) && Enum.IsDefined(kind);
    }
}
