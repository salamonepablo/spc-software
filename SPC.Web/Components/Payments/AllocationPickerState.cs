using System.Resources;
using Microsoft.Extensions.Localization;
using SPC.Web.Localization;
using SPC.Web.Services.Models;

namespace SPC.Web.Components.Payments;

/// <summary>
/// One open document offered by the allocation picker, with the user's selection and amount.
/// </summary>
public sealed class AllocationPickerRow
{
    public ReceivableDocumentDto Document { get; init; } = new();
    public bool IsSelected { get; set; }
    public decimal Amount { get; set; }
}

/// <summary>
/// UI-independent state of the payment allocation picker: selection, default amounts,
/// live totals and the client-side checks of S3 (the API remains authoritative).
/// </summary>
public sealed class AllocationPickerState
{
    private readonly List<AllocationPickerRow> rows = new();
    private readonly IStringLocalizer? localizer;

    /// <summary>A state whose validation messages use the default (Spanish) texts.</summary>
    public AllocationPickerState()
    {
    }

    /// <summary>A state whose validation messages follow the culture of the localizer.</summary>
    public AllocationPickerState(IStringLocalizer<PaymentsResource> localizer)
    {
        this.localizer = localizer;
    }

    public IReadOnlyList<AllocationPickerRow> Rows => rows;
    public decimal AvailableAmount { get; private set; }
    public decimal TotalAllocated => rows.Where(row => row.IsSelected).Sum(row => row.Amount);
    public decimal UnallocatedAmount => AvailableAmount - TotalAllocated;
    public bool HasSelection => rows.Any(row => row.IsSelected);
    public IReadOnlyList<string> Errors => Validate();
    public bool IsValid => Errors.Count == 0;

    /// <summary>
    /// Name of the document in the user's language (from its type code and parts), or the API description when the code
    /// is unknown. A state without localizer names documents in the default (Spanish) language.
    /// </summary>
    public string Describe(ReceivableDocumentDto document) => DocumentTypeTexts.Describe(
        document.DocumentTypeCode, document.DocumentLetter, document.PointOfSale, document.Number, document.Description,
        localizer is null ? System.Globalization.CultureInfo.InvariantCulture : System.Globalization.CultureInfo.CurrentUICulture);

    public void SetAvailableAmount(decimal amount) => AvailableAmount = amount;

    /// <summary>Replaces the listed documents, keeping the selection of documents that are still listed.</summary>
    public void SetDocuments(IEnumerable<ReceivableDocumentDto> documents)
    {
        var previous = rows.Where(row => row.IsSelected).ToDictionary(row => Key(row.Document.DocumentKind, row.Document.DocumentId));
        rows.Clear();
        foreach (var document in documents)
        {
            previous.TryGetValue(Key(document.DocumentKind, document.DocumentId), out var selected);
            rows.Add(new AllocationPickerRow { Document = document, IsSelected = selected != null, Amount = selected?.Amount ?? 0m });
        }
    }

    /// <summary>Checking a document defaults its amount to min(outstanding, remaining amount).</summary>
    public void SetSelected(AllocationPickerRow row, bool selected)
    {
        if (row.IsSelected == selected)
            return;

        row.IsSelected = selected;
        row.Amount = selected ? DefaultAmount(row) : 0m;
    }

    public void SetAmount(AllocationPickerRow row, decimal amount) => row.Amount = amount;

    public bool Contains(string documentKind, int documentId) => Find(documentKind, documentId) != null;

    public bool TryPreselect(string documentKind, int documentId)
    {
        var row = Find(documentKind, documentId);
        if (row == null)
            return false;

        SetSelected(row, true);
        return true;
    }

    private AllocationPickerRow? Find(string documentKind, int documentId) => rows.FirstOrDefault(candidate =>
        candidate.Document.DocumentId == documentId &&
        string.Equals(candidate.Document.DocumentKind, documentKind, StringComparison.OrdinalIgnoreCase));

    public void Clear() => rows.Clear();

    public List<CreatePaymentAllocationDto> ToAllocations() => rows
        .Where(row => row.IsSelected)
        .Select(row => new CreatePaymentAllocationDto
        {
            DocumentKind = row.Document.DocumentKind,
            DocumentId = row.Document.DocumentId,
            Amount = row.Amount
        })
        .ToList();

    private decimal DefaultAmount(AllocationPickerRow row)
    {
        var remaining = AvailableAmount - rows.Where(other => other.IsSelected && other != row).Sum(other => other.Amount);
        return Math.Round(Math.Max(0m, Math.Min(row.Document.Outstanding, remaining)), 2, MidpointRounding.ToZero);
    }

    private List<string> Validate()
    {
        var errors = new List<string>();
        foreach (var row in rows.Where(row => row.IsSelected))
        {
            var description = Describe(row.Document);
            if (row.Amount <= 0)
                errors.Add(PaymentTexts.Get(localizer, "Alloc_Error_AmountPositive", description));
            else if (decimal.Round(row.Amount, 2) != row.Amount)
                errors.Add(PaymentTexts.Get(localizer, "Alloc_Error_Decimals", description));
            else if (row.Amount > row.Document.Outstanding)
                errors.Add(PaymentTexts.Get(localizer, "Alloc_Error_ExceedsOutstanding", description));
        }

        if (TotalAllocated > AvailableAmount)
            errors.Add(PaymentTexts.Get(localizer, "Alloc_Error_ExceedsAvailable"));
        return errors;
    }

    private static string Key(string documentKind, int documentId) => $"{documentKind.ToUpperInvariant()}:{documentId}";
}

/// <summary>
/// Texts of the payment components: from the localizer of the screen, or the default (Spanish) resource when none is given.
/// </summary>
internal static class PaymentTexts
{
    private static readonly ResourceManager DefaultTexts = new("SPC.Web.Resources.PaymentsResource", typeof(PaymentsResource).Assembly);

    public static string Get(IStringLocalizer? localizer, string key, params object[] arguments)
    {
        if (localizer is not null)
        {
            return localizer[key, arguments].Value;
        }

        var format = DefaultTexts.GetString(key, System.Globalization.CultureInfo.InvariantCulture) ?? key;
        return string.Format(System.Globalization.CultureInfo.InvariantCulture, format, arguments);
    }
}

/// <summary>
/// Labels of the document settlement status returned by the API: in the language of the localizer, or the default
/// (Spanish) when none is given.
/// </summary>
public static class SettlementStatusLabel
{
    public static string For(string? status, IStringLocalizer<PaymentsResource>? localizer = null) => status switch
    {
        "Pending" => PaymentTexts.Get(localizer, "Status_Pending"),
        "Partial" => PaymentTexts.Get(localizer, "Status_Partial"),
        "Paid" => PaymentTexts.Get(localizer, "Status_Paid"),
        "Unknown" => PaymentTexts.Get(localizer, "Status_Unknown"),
        _ => status ?? ""
    };

    public static string BadgeClass(string? status) => status switch
    {
        "Pending" => "bg-warning text-dark",
        "Partial" => "bg-info text-dark",
        "Paid" => "bg-success",
        _ => "bg-secondary"
    };
}
