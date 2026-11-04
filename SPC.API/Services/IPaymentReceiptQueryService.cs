using SPC.API.Contracts.Payments;

namespace SPC.API.Services;

public interface IPaymentReceiptQueryService
{
    Task<PaymentReceiptResponse?> GetByIdAsync(int paymentId, CancellationToken cancellationToken = default);
}
