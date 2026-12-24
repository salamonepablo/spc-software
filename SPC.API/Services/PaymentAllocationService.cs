using SPC.API.Contracts.Payments;
using SPC.Shared.Models;
using SPC.Shared.Settlement;
using SPC.Shared.Errors;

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
                throw new PaymentAllocationValidationException(BusinessErrorCodes.AllocationKindInvalid, $"Tipo de comprobante no válido: {item.DocumentKind}", item.DocumentKind);
            if (!DocumentSettlement.CanAllocate(context.Line, kind))
                throw context.Line == AccountLineType.Billing
                    ? new PaymentAllocationValidationException(BusinessErrorCodes.AllocationBillingLineTargets, "Un pago de Línea 1 solo puede imputarse a Facturas y ND")
                    : new PaymentAllocationValidationException(BusinessErrorCodes.AllocationBudgetLineTargets, "Un pago de Línea 2 solo puede imputarse a Presupuestos y NDI");

            var document = await _documentQueryService.GetAsync(kind, item.DocumentId)
                ?? throw new PaymentAllocationValidationException(BusinessErrorCodes.AllocationDocumentNotFound, "Comprobante no encontrado");
            if (document.CustomerId != context.CustomerId)
                throw new PaymentAllocationValidationException(BusinessErrorCodes.AllocationDocumentOtherCustomer, "El comprobante no pertenece al cliente del pago");
            if (document.IsVoided)
                throw new PaymentAllocationValidationException(BusinessErrorCodes.AllocationDocumentVoided, "El comprobante está anulado");

            targets.Add((kind, item.DocumentId, item.Amount, document.Outstanding));
        }

        if (targets.GroupBy(target => (target.Kind, target.DocumentId)).Any(group => group.Count() > 1))
            throw new PaymentAllocationValidationException(BusinessErrorCodes.AllocationDocumentRepeated, "El comprobante está repetido en la imputación");

        var errors = DocumentSettlement.ValidateAllocationsDetailed(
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
