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

    public IReadOnlyList<AllocationPickerRow> Rows => rows;
    public decimal AvailableAmount { get; private set; }
    public decimal TotalAllocated => rows.Where(row => row.IsSelected).Sum(row => row.Amount);
    public decimal UnallocatedAmount => AvailableAmount - TotalAllocated;
    public bool HasSelection => rows.Any(row => row.IsSelected);
    public IReadOnlyList<string> Errors => Validate();
    public bool IsValid => Errors.Count == 0;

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
            var description = row.Document.Description;
            if (row.Amount <= 0)
                errors.Add($"El importe imputado a {description} debe ser mayor a cero.");
            else if (decimal.Round(row.Amount, 2) != row.Amount)
                errors.Add($"El importe imputado a {description} debe tener como máximo 2 decimales.");
            else if (row.Amount > row.Document.Outstanding)
                errors.Add($"El importe imputado a {description} supera su saldo pendiente.");
        }

        if (TotalAllocated > AvailableAmount)
            errors.Add("El total imputado supera el importe disponible.");
        return errors;
    }

    private static string Key(string documentKind, int documentId) => $"{documentKind.ToUpperInvariant()}:{documentId}";
}

/// <summary>
/// Spanish labels of the document settlement status returned by the API.
/// </summary>
public static class SettlementStatusLabel
{
    public static string For(string? status) => status switch
    {
        "Pending" => "Pendiente",
        "Partial" => "Parcial",
        "Paid" => "Pagado",
        "Unknown" => "Sin determinar",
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
