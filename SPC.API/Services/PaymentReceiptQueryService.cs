using Microsoft.EntityFrameworkCore;
using SPC.API.Contracts.Payments;
using SPC.API.Data;
using SPC.Shared.Formatting;
using SPC.Shared.Models;

namespace SPC.API.Services;

public sealed class PaymentReceiptQueryService : IPaymentReceiptQueryService
{
    private readonly SPCDbContext _db;

    public PaymentReceiptQueryService(SPCDbContext db) => _db = db;

    public async Task<PaymentReceiptResponse?> GetByIdAsync(int paymentId, CancellationToken cancellationToken = default)
    {
        var payment = await _db.Payments.AsNoTracking()
            .Include(item => item.Customer).ThenInclude(customer => customer!.TaxCondition)
            .Include(item => item.Branch)
            .Include(item => item.Details).ThenInclude(detail => detail.PaymentMethod)
            .AsSplitQuery()
            .SingleOrDefaultAsync(item => item.Id == paymentId, cancellationToken);
        if (payment == null)
            return null;

        var customer = payment.Customer;
        return new PaymentReceiptResponse
        {
            PaymentId = payment.Id,
            PointOfSale = payment.Branch?.PointOfSale ?? 0,
            PaymentNumber = payment.PaymentNumber,
            PaymentDate = payment.PaymentDate,
            AppliesTo = payment.AppliesTo == AccountLineType.Billing ? "Billing" : "Budget",
            IsVoided = payment.IsVoided,
            CustomerName = customer?.CompanyName ?? "",
            CustomerCuit = TaxIdFormat.Format(customer?.CUIT),
            CustomerAddress = customer?.Address,
            CustomerCity = customer?.City,
            CustomerPhone = customer?.Phone,
            CustomerTaxCondition = customer?.TaxCondition?.Description,
            TotalAmount = payment.TotalAmount,
            Notes = payment.AppliesToDescription,
            Details = payment.Details.OrderBy(detail => detail.LineNumber).Select(detail => new PaymentReceiptDetailResponse
            {
                PaymentMethodCode = detail.PaymentMethod?.Code ?? "",
                PaymentMethodDescription = detail.PaymentMethod?.Description ?? "",
                PaymentMethodType = detail.PaymentMethod?.Type ?? PaymentMethodType.Other,
                Amount = detail.Amount
            }).ToList()
        };
    }
}
