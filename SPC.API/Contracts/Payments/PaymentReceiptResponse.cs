using SPC.Shared.Models;

namespace SPC.API.Contracts.Payments;

/// <summary>
/// Printed receipt presentation: Official (Billing line) or X (Budget line).
/// </summary>
public enum ReceiptFormat
{
    Official,
    X
}

/// <summary>
/// Data needed to print a payment receipt.
/// </summary>
public sealed class PaymentReceiptResponse
{
    public int PaymentId { get; set; }
    public int PointOfSale { get; set; }
    public long PaymentNumber { get; set; }
    public DateTime PaymentDate { get; set; }
    public string AppliesTo { get; set; } = "";
    public bool IsVoided { get; set; }
    public string CustomerName { get; set; } = "";
    public string? CustomerCuit { get; set; }
    public string? CustomerAddress { get; set; }
    public string? CustomerCity { get; set; }
    public string? CustomerPhone { get; set; }
    public string? CustomerTaxCondition { get; set; }
    public decimal TotalAmount { get; set; }
    public string? Notes { get; set; }
    public List<PaymentReceiptDetailResponse> Details { get; set; } = new();

    public string FormattedNumber => $"{PointOfSale:0000}-{PaymentNumber:00000000}";
}

public sealed class PaymentReceiptDetailResponse
{
    public string PaymentMethodCode { get; set; } = "";
    public string PaymentMethodDescription { get; set; } = "";
    public PaymentMethodType PaymentMethodType { get; set; }
    public decimal Amount { get; set; }
}
