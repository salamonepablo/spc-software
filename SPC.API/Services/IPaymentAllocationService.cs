using SPC.API.Contracts.Payments;
using SPC.Shared.Models;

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

public sealed class PaymentAllocationValidationException : InvalidOperationException
{
    public PaymentAllocationValidationException(IReadOnlyList<string> errors) : base(string.Join("; ", errors))
    {
        Errors = errors;
    }

    public PaymentAllocationValidationException(string error) : this(new[] { error })
    {
    }

    public IReadOnlyList<string> Errors { get; }
}
