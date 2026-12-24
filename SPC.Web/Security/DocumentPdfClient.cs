namespace SPC.Web.Security;

/// <summary>
/// Fetches PDFs from the API with the session's bearer token (typed client with <see cref="BearerTokenHandler"/>).
/// The caller owns and disposes the response; the body is not buffered.
/// </summary>
public interface IDocumentPdfClient
{
    Task<HttpResponseMessage> GetDeliveryNotePdfAsync(int id, bool download, CancellationToken cancellationToken);

    Task<HttpResponseMessage> GetPaymentReceiptPdfAsync(int paymentId, string format, bool download, CancellationToken cancellationToken);

    Task<HttpResponseMessage> GetInvoicePdfAsync(int id, bool download, CancellationToken cancellationToken);

    Task<HttpResponseMessage> GetCreditNotePdfAsync(int id, bool download, CancellationToken cancellationToken);

    Task<HttpResponseMessage> GetDebitNotePdfAsync(int id, bool download, CancellationToken cancellationToken);

    Task<HttpResponseMessage> GetQuotePdfAsync(int id, bool download, CancellationToken cancellationToken);
}

public sealed class DocumentPdfClient(HttpClient http) : IDocumentPdfClient
{
    public Task<HttpResponseMessage> GetDeliveryNotePdfAsync(int id, bool download, CancellationToken cancellationToken) =>
        GetAsync(download ? $"/api/delivery-notes/{id}/pdf/download" : $"/api/delivery-notes/{id}/pdf", cancellationToken);

    public Task<HttpResponseMessage> GetPaymentReceiptPdfAsync(int paymentId, string format, bool download, CancellationToken cancellationToken)
    {
        var path = download ? $"/api/payments/{paymentId}/receipt/pdf/download" : $"/api/payments/{paymentId}/receipt/pdf";
        return GetAsync($"{path}?format={Uri.EscapeDataString(format)}", cancellationToken);
    }

    public Task<HttpResponseMessage> GetInvoicePdfAsync(int id, bool download, CancellationToken cancellationToken) =>
        GetAsync(Pdf("invoices", id, download), cancellationToken);

    public Task<HttpResponseMessage> GetCreditNotePdfAsync(int id, bool download, CancellationToken cancellationToken) =>
        GetAsync(Pdf("notas-credito", id, download), cancellationToken);

    public Task<HttpResponseMessage> GetDebitNotePdfAsync(int id, bool download, CancellationToken cancellationToken) =>
        GetAsync(Pdf("notas-debito", id, download), cancellationToken);

    public Task<HttpResponseMessage> GetQuotePdfAsync(int id, bool download, CancellationToken cancellationToken) =>
        GetAsync(Pdf("quotes", id, download), cancellationToken);

    private static string Pdf(string resource, int id, bool download) =>
        download ? $"/api/{resource}/{id}/pdf/download" : $"/api/{resource}/{id}/pdf";

    private Task<HttpResponseMessage> GetAsync(string path, CancellationToken cancellationToken) =>
        http.GetAsync(path, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
}
