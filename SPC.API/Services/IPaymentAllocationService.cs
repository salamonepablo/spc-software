using SPC.API.Contracts.Payments;
using SPC.Shared.Models;
using SPC.Shared.Errors;

namespace SPC.API.Services;

public interface IPaymentAllocationService
{
    /// <summary>
    /// Validates requested allocations for a payment and builds the allocation entities without saving them.
    /// Throws <see cref="PaymentAllocationValidationException"/> when any rule is violated.
    /// </summary>
    Task<IReadOnlyList<PaymentAllocation>> PrepareAsync(
        PaymentAllocationContext context,
        IReadOnlyCollection<CreatePaymentAllocationRequest> requested);
}

/// <summary>Payment state the requested allocations are validated against.</summary>
public sealed record PaymentAllocationContext(
    int CustomerId,
    AccountLineType Line,
    decimal PaymentTotal,
    decimal AlreadyAllocated,
    DateTime AllocatedAt);

/// <summary>
/// One or more allocation rules were violated. The message joins the Spanish texts with "; " as always; each error
/// keeps its code and parameters in <see cref="Details"/>. A single error shares its code and parameters with the
/// exception; several errors use <see cref="BusinessErrorCodes.AllocationInvalid"/>.
/// </summary>
public sealed class PaymentAllocationValidationException : BusinessRuleException
{
    public PaymentAllocationValidationException(IReadOnlyList<BusinessError> details)
        : base(CodeOf(details), string.Join("; ", details.Select(detail => detail.Message)), ParametersOf(details))
    {
        Details = details;
        Errors = details.Select(detail => detail.Message).ToList();
    }

    public PaymentAllocationValidationException(string code, string error, params object?[] parameters)
        : this([new BusinessError(code, error, parameters)])
    {
    }

    public IReadOnlyList<string> Errors { get; }

    public IReadOnlyList<BusinessError> Details { get; }

    private static string CodeOf(IReadOnlyList<BusinessError> details) =>
        details.Count == 1 ? details[0].Code : BusinessErrorCodes.AllocationInvalid;

    private static IReadOnlyList<string> ParametersOf(IReadOnlyList<BusinessError> details) =>
        details.Count == 1 ? details[0].Parameters : [];
}
