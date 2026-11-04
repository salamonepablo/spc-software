namespace SPC.Web.Security;

/// <summary>
/// Web routes that proxy API PDFs with the cookie session; the browser never calls the API directly (S5).
/// </summary>
public static class PrintRoutes
{
    public static string DeliveryNote(int id, bool download = false) =>
        download ? $"/print/delivery-notes/{id}?download=true" : $"/print/delivery-notes/{id}";

    public static string PaymentReceipt(int paymentId, string format, bool download = false)
    {
        var route = $"/print/payments/{paymentId}/receipt?format={Uri.EscapeDataString(format)}";
        return download ? route + "&download=true" : route;
    }
}
