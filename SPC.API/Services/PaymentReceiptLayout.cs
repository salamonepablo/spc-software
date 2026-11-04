using SPC.API.Contracts.Payments;
using SPC.Shared.Models;

namespace SPC.API.Services;

public sealed record ReceiptLine(string Label, decimal Amount);

/// <summary>
/// Pure receipt layout rules (no PDF dependency): detail lines, default format and text wrapping.
/// </summary>
public static class PaymentReceiptLayout
{
    private const string Cash = "Efectivo";
    private const string Transfer = "Transferencia";
    private const string Checks = "Cheques Varios";
    private const string Retentions = "Retenciones";
    private const string Scrap = "Rezago";
    private const string Goods = "Mercadería";
    private const string Card = "Tarjeta";
    private const string Other = "Otros";

    private static readonly string[] OfficialLines = [Cash, Transfer, Checks, Retentions];
    private static readonly string[] XLines = [Cash, Transfer, Checks, Scrap, Goods, Card];
    private static readonly string[] CanonicalOrder = [Cash, Transfer, Checks, Retentions, Scrap, Goods, Card, Other];

    /// <summary>
    /// Groups payment methods into the legacy receipt lines. Fixed lines of the format are always present
    /// (0 when absent); amounts whose line the format does not print are appended so the detail adds up to the total.
    /// </summary>
    public static IReadOnlyList<ReceiptLine> BuildLines(ReceiptFormat format, IEnumerable<PaymentReceiptDetailResponse> details)
    {
        var totals = details
            .GroupBy(LineFor)
            .ToDictionary(group => group.Key, group => group.Sum(detail => detail.Amount));
        var fixedLines = format == ReceiptFormat.Official ? OfficialLines : XLines;
        var lines = fixedLines.Select(label => new ReceiptLine(label, totals.GetValueOrDefault(label))).ToList();
        lines.AddRange(CanonicalOrder
            .Where(label => !fixedLines.Contains(label) && totals.TryGetValue(label, out var amount) && amount != 0)
            .Select(label => new ReceiptLine(label, totals[label])));
        return lines;
    }

    public static ReceiptFormat DefaultFormatFor(string appliesTo) =>
        string.Equals(appliesTo, "Budget", StringComparison.OrdinalIgnoreCase) ? ReceiptFormat.X : ReceiptFormat.Official;

    public static bool TryParseFormat(string? value, out ReceiptFormat format)
    {
        format = ReceiptFormat.Official;
        if (string.Equals(value?.Trim(), "Official", StringComparison.OrdinalIgnoreCase))
            return true;
        if (!string.Equals(value?.Trim(), "X", StringComparison.OrdinalIgnoreCase))
            return false;
        format = ReceiptFormat.X;
        return true;
    }

    /// <summary>Splits text on spaces into lines of at most <paramref name="maxLength"/> characters (legacy 50).</summary>
    public static IReadOnlyList<string> Wrap(string text, int maxLength)
    {
        var lines = new List<string>();
        var current = "";
        foreach (var word in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var candidate = current.Length == 0 ? word : $"{current} {word}";
            if (candidate.Length > maxLength && current.Length > 0)
            {
                lines.Add(current);
                current = word;
            }
            else
            {
                current = candidate;
            }
        }
        if (current.Length > 0)
            lines.Add(current);
        return lines;
    }

    private static string LineFor(PaymentReceiptDetailResponse detail)
    {
        if (IsRetention(detail))
            return Retentions;

        return detail.PaymentMethodCode.Trim().ToUpperInvariant() switch
        {
            "EF" => Cash,
            "TR" => Transfer,
            "CH" => Checks,
            "TC" or "TD" => Card,
            "RZ" => Scrap,
            "ME" => Goods,
            _ => detail.PaymentMethodType switch
            {
                PaymentMethodType.Cash => Cash,
                PaymentMethodType.Transfer => Transfer,
                PaymentMethodType.Check => Checks,
                PaymentMethodType.Card => Card,
                PaymentMethodType.Barter => Goods,
                _ => Other
            }
        };
    }

    // No retention payment method is seeded yet; recognise one by code or description.
    private static bool IsRetention(PaymentReceiptDetailResponse detail)
    {
        var code = detail.PaymentMethodCode.Trim().ToUpperInvariant();
        return code is "RE" or "RT" or "RET" ||
               detail.PaymentMethodDescription.Contains("reten", StringComparison.OrdinalIgnoreCase);
    }
}
