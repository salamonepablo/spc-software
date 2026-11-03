namespace SPC.API.Contracts.Payments;

/// <summary>Allocates the unallocated remainder of an existing payment to receivable documents.</summary>
public class AllocatePaymentRequest
{
    public List<CreatePaymentAllocationRequest> Allocations { get; set; } = new();
}

/// <summary>Manually reverses one allocation of a payment; the reason is required.</summary>
public class ReversePaymentAllocationRequest
{
    public string? Reason { get; set; }
}
