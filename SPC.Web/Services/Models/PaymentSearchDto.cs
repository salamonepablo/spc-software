namespace SPC.Web.Services.Models;

public class PaymentSearchDto
{
    public DateTime? DateFrom { get; set; }
    public DateTime? DateTo { get; set; }
    public string Status { get; set; } = "All";
    public int? CustomerId { get; set; }
    public int? BranchId { get; set; }
    public string? AppliesTo { get; set; }
    public long? PaymentNumber { get; set; }
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 25;
}

public class PaymentSearchResultDto
{
    public DateTime? DateFrom { get; set; }
    public DateTime? DateTo { get; set; }
    public List<PaymentSearchItemDto> Items { get; set; } = new();
    public int TotalCount { get; set; }
    public int Page { get; set; }
    public int PageSize { get; set; }
}

public class PaymentSearchItemDto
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
