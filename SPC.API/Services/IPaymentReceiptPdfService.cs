using SPC.API.Contracts.Payments;

namespace SPC.API.Services;

public interface IPaymentReceiptPdfService
{
    byte[] Create(PaymentReceiptResponse receipt, ReceiptFormat format);
}
