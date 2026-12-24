using System.Globalization;
using SPC.Shared.Errors;
using SPC.Shared.Models;

namespace SPC.Shared.Settlement;

/// <summary>Requested allocation amount and the target document's current outstanding balance.</summary>
public sealed record AllocationCandidate(decimal Amount, decimal DocumentOutstanding);

public sealed record DocumentSettlementResult(
    decimal NetTotal,
    decimal Allocated,
    decimal Outstanding,
    DocumentSettlementStatus Status);

/// <summary>
/// Pure settlement rules for receivable documents and payment allocations.
/// Outstanding = Total - active linked credit notes - active allocations.
/// </summary>
public static class DocumentSettlement
{
    public static DocumentSettlementResult Calculate(
        decimal total,
        decimal linkedCreditNotes,
        decimal activeAllocations,
        bool isHistorical)
    {
        var netTotal = Math.Max(0m, total - linkedCreditNotes);
        var outstanding = Math.Max(0m, netTotal - activeAllocations);

        var status = (isHistorical && activeAllocations == 0m)
            ? DocumentSettlementStatus.Unknown
            : outstanding == 0m
                ? DocumentSettlementStatus.Paid
                : activeAllocations == 0m
                    ? DocumentSettlementStatus.Pending
                    : DocumentSettlementStatus.Partial;

        return new DocumentSettlementResult(netTotal, activeAllocations, outstanding, status);
    }

    public static bool CanAllocate(AccountLineType line, AllocatableDocumentKind kind) => line switch
    {
        AccountLineType.Billing => kind is AllocatableDocumentKind.Invoice or AllocatableDocumentKind.DebitNote,
        AccountLineType.Budget => kind is AllocatableDocumentKind.Quote or AllocatableDocumentKind.InternalDebitNote,
        _ => false
    };

    public static IReadOnlyList<string> ValidateAllocations(
        decimal paymentTotal,
        decimal alreadyAllocated,
        IReadOnlyCollection<AllocationCandidate> requested) =>
        ValidateAllocationsDetailed(paymentTotal, alreadyAllocated, requested).Select(error => error.Message).ToList();

    /// <summary>
    /// Same rules as <see cref="ValidateAllocations"/>, with each error carrying its stable code and the amounts its
    /// text contains (as culture independent "0.00" strings) so clients can translate it.
    /// </summary>
    public static IReadOnlyList<BusinessError> ValidateAllocationsDetailed(
        decimal paymentTotal,
        decimal alreadyAllocated,
        IReadOnlyCollection<AllocationCandidate> requested)
    {
        var errors = new List<BusinessError>();

        if (requested.Any(candidate => candidate.Amount <= 0m || decimal.Round(candidate.Amount, 2) != candidate.Amount))
        {
            errors.Add(new BusinessError(
                BusinessErrorCodes.AllocationAmountInvalid,
                "Cada importe imputado debe ser positivo y tener como máximo 2 decimales"));
            return errors;
        }

        foreach (var candidate in requested.Where(candidate => candidate.Amount > candidate.DocumentOutstanding))
        {
            var amount = Format(candidate.Amount);
            var outstanding = Format(candidate.DocumentOutstanding);
            errors.Add(new BusinessError(
                BusinessErrorCodes.AllocationExceedsBalance,
                $"El importe imputado ({amount}) supera el saldo pendiente del comprobante ({outstanding})",
                amount,
                outstanding));
        }

        var available = paymentTotal - alreadyAllocated;
        var requestedTotal = requested.Sum(candidate => candidate.Amount);
        if (requestedTotal > available)
        {
            var total = Format(requestedTotal);
            var balance = Format(available);
            errors.Add(new BusinessError(
                BusinessErrorCodes.AllocationExceedsPayment,
                $"La suma imputada ({total}) supera el saldo a cuenta del pago ({balance})",
                total,
                balance));
        }

        return errors;
    }

    private static string Format(decimal value) => value.ToString("0.00", CultureInfo.InvariantCulture);
}
