namespace SPC.API.Contracts.Payments;

/// <summary>
/// Read-only payment detail response for navigation flows.
/// </summary>
public class PaymentDetailResponse
{
    public int Id { get; set; }
    public int BranchId { get; set; }
    public string BranchName { get; set; } = "";
    public long PaymentNumber { get; set; }
    public DateTime PaymentDate { get; set; }
    public int CustomerId { get; set; }
    public string CustomerName { get; set; } = "";
    public string? CustomerCUIT { get; set; }
    public decimal TotalAmount { get; set; }
    public string AppliesTo { get; set; } = "";
    public bool IsVoided { get; set; }
    public string? AppliesToDescription { get; set; }
    public List<PaymentMethodLineResponse> Details { get; set; } = new();
    public List<PaymentAllocationResponse> Allocations { get; set; } = new();
    public decimal AllocatedAmount { get; set; }
    public decimal UnallocatedAmount { get; set; }
}

public class PaymentAllocationResponse
{
    public int Id { get; set; }
    public string DocumentKind { get; set; } = "";
    public int DocumentId { get; set; }
    public string DocumentDescription { get; set; } = "";
    public decimal Amount { get; set; }
    public DateTime AllocatedAt { get; set; }
    public bool IsReversed { get; set; }
    public DateTime? ReversedAt { get; set; }
    public string? ReversalReason { get; set; }
}

public class PaymentMethodLineResponse
{
    public int Id { get; set; }
    public int LineNumber { get; set; }
    public int PaymentMethodId { get; set; }
    public string PaymentMethodCode { get; set; } = "";
    public string PaymentMethodDescription { get; set; } = "";
    public decimal Amount { get; set; }
    public string? Notes { get; set; }
}
