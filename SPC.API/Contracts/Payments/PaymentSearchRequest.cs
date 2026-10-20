namespace SPC.API.Contracts.Payments;

public class PaymentSearchRequest
{
    public DateTime? DateFrom { get; set; }
    public DateTime? DateTo { get; set; }
    public string? Status { get; set; }
    public int? CustomerId { get; set; }
    public int? BranchId { get; set; }
    public string? AppliesTo { get; set; }
    public long? PaymentNumber { get; set; }
    public int? Page { get; set; }
    public int? PageSize { get; set; }
}

public class PaymentSearchResponse
{
    public DateTime? DateFrom { get; set; }
    public DateTime? DateTo { get; set; }
    public List<PaymentSearchItemResponse> Items { get; set; } = new();
    public int TotalCount { get; set; }
    public int Page { get; set; }
    public int PageSize { get; set; }
}

public class PaymentSearchItemResponse
{
    public int Id { get; set; }
    public int BranchId { get; set; }
    public string BranchName { get; set; } = "";
    public long PaymentNumber { get; set; }
    public DateTime PaymentDate { get; set; }
    public int CustomerId { get; set; }
    public string CustomerName { get; set; } = "";
    public decimal TotalAmount { get; set; }
    public string AppliesTo { get; set; } = "";
    public bool IsVoided { get; set; }
}
