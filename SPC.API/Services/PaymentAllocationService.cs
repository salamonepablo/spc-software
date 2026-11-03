using SPC.API.Contracts.Payments;
using SPC.Shared.Models;
using SPC.Shared.Settlement;

namespace SPC.API.Services;

public class PaymentAllocationService : IPaymentAllocationService
{
    private readonly IReceivableDocumentQueryService _documentQueryService;

    public PaymentAllocationService(IReceivableDocumentQueryService documentQueryService) =>
        _documentQueryService = documentQueryService;

    public async Task<IReadOnlyList<PaymentAllocation>> PrepareAsync(
        PaymentAllocationContext context,
        IReadOnlyCollection<CreatePaymentAllocationRequest> requested)
    {
        if (requested.Count == 0)
            return Array.Empty<PaymentAllocation>();

        var targets = new List<(AllocatableDocumentKind Kind, int DocumentId, decimal Amount, decimal Outstanding)>();
        foreach (var item in requested)
        {
            if (!ReceivableDocumentFormat.TryParseKind(item.DocumentKind, out var kind))
                throw new PaymentAllocationValidationException($"Tipo de comprobante no válido: {item.DocumentKind}");
            if (!DocumentSettlement.CanAllocate(context.Line, kind))
                throw new PaymentAllocationValidationException(context.Line == AccountLineType.Billing
                    ? "Un pago de Línea 1 solo puede imputarse a Facturas y ND"
                    : "Un pago de Línea 2 solo puede imputarse a Presupuestos y NDI");

            var document = await _documentQueryService.GetAsync(kind, item.DocumentId)
                ?? throw new PaymentAllocationValidationException("Comprobante no encontrado");
            if (document.CustomerId != context.CustomerId)
                throw new PaymentAllocationValidationException("El comprobante no pertenece al cliente del pago");
            if (document.IsVoided)
                throw new PaymentAllocationValidationException("El comprobante está anulado");

            targets.Add((kind, item.DocumentId, item.Amount, document.Outstanding));
        }

        if (targets.GroupBy(target => (target.Kind, target.DocumentId)).Any(group => group.Count() > 1))
            throw new PaymentAllocationValidationException("El comprobante está repetido en la imputación");

        var errors = DocumentSettlement.ValidateAllocations(
            context.PaymentTotal,
            context.AlreadyAllocated,
            targets.Select(target => new AllocationCandidate(target.Amount, target.Outstanding)).ToList());
        if (errors.Count > 0)
            throw new PaymentAllocationValidationException(errors);

        return targets.Select(target => Build(target.Kind, target.DocumentId, target.Amount, context.AllocatedAt)).ToList();
    }

    private static PaymentAllocation Build(AllocatableDocumentKind kind, int documentId, decimal amount, DateTime allocatedAt) => new()
    {
        DocumentKind = kind,
        InvoiceId = kind == AllocatableDocumentKind.Invoice ? documentId : null,
        DebitNoteId = kind == AllocatableDocumentKind.DebitNote ? documentId : null,
        QuoteId = kind == AllocatableDocumentKind.Quote ? documentId : null,
        InternalDebitNoteId = kind == AllocatableDocumentKind.InternalDebitNote ? documentId : null,
        Amount = amount,
        AllocatedAt = allocatedAt
    };
}
