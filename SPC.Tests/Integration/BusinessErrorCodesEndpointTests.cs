using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using SPC.Shared.Errors;
using SPC.Tests.Infrastructure;

namespace SPC.Tests.Integration;

/// <summary>
/// Stable machine codes next to the Spanish error texts of the business API (i18n S1, T7b): purely additive, the
/// <c>error</c> text and the status code stay identical, <c>code</c> is added and <c>parameters</c> when the text
/// holds values. One representative error per area.
/// </summary>
public class BusinessErrorCodesEndpointTests : IClassFixture<SPCWebApplicationFactory>
{
    private const string Missing = "999999";
    private readonly HttpClient _client;

    public BusinessErrorCodesEndpointTests(SPCWebApplicationFactory factory)
    {
        _client = factory.CreateClient();
    }

    private static readonly object InvoiceForUnknownCustomer = new { customerId = 999999, branchId = 1, details = Array.Empty<object>() };
    private static readonly object InvoiceForUnknownBranch = new { customerId = 1, branchId = 999999, details = Array.Empty<object>() };
    private static readonly object InvoiceForUnknownProduct = new
    {
        customerId = 1, branchId = 1, details = new[] { new { productId = 999999, quantity = 1 } }
    };

    /// <summary>Method, url, body, expected status, expected Spanish text, expected code, expected parameters.</summary>
    public static TheoryData<string, string, object?, HttpStatusCode, string, string, string[]> Cases() => new()
    {
        // Customers
        { "GET", $"/api/clientes/{Missing}", null, HttpStatusCode.NotFound, "Customer no encontrado", BusinessErrorCodes.CustomerNotFound, [] },
        { "GET", "/api/clientes/buscar", null, HttpStatusCode.BadRequest, "Debe proporcionar un Name para buscar", BusinessErrorCodes.CustomerSearchTermRequired, [] },
        { "DELETE", $"/api/clientes/{Missing}", null, HttpStatusCode.NotFound, "Customer no encontrado", BusinessErrorCodes.CustomerNotFound, [] },
        // Products
        { "GET", $"/api/productos/{Missing}", null, HttpStatusCode.NotFound, "Product no encontrado", BusinessErrorCodes.ProductNotFound, [] },
        { "GET", "/api/productos/buscar", null, HttpStatusCode.BadRequest, "Debe proporcionar una descripción", BusinessErrorCodes.ProductSearchTermRequired, [] },
        // Invoices
        { "GET", $"/api/invoices/{Missing}", null, HttpStatusCode.NotFound, "Invoice not found", BusinessErrorCodes.InvoiceNotFound, [] },
        { "GET", $"/api/facturas/{Missing}", null, HttpStatusCode.NotFound, "Invoice not found", BusinessErrorCodes.InvoiceNotFound, [] },
        { "GET", "/api/invoices/buscar", null, HttpStatusCode.BadRequest, "Search term is required", BusinessErrorCodes.InvoiceSearchTermRequired, [] },
        { "POST", $"/api/invoices/{Missing}/anular", new { motivo = "x" }, HttpStatusCode.NotFound, "Invoice not found or already voided", BusinessErrorCodes.InvoiceNotFoundOrAlreadyVoided, [] },
        { "POST", "/api/invoices", InvoiceForUnknownCustomer, HttpStatusCode.BadRequest, "Customer 999999 no encontrado", BusinessErrorCodes.CustomerNotFoundById, [Missing] },
        { "POST", "/api/invoices", InvoiceForUnknownBranch, HttpStatusCode.BadRequest, "Sucursal 999999 no encontrada", BusinessErrorCodes.BranchNotFoundById, [Missing] },
        { "POST", "/api/invoices", InvoiceForUnknownProduct, HttpStatusCode.BadRequest, "Product 999999 no encontrado", BusinessErrorCodes.ProductNotFoundById, [Missing] },
        // Credit notes
        { "GET", $"/api/notas-credito/{Missing}", null, HttpStatusCode.NotFound, "Nota de credito no encontrada", BusinessErrorCodes.CreditNoteNotFound, [] },
        { "GET", "/api/notas-credito/buscar", null, HttpStatusCode.BadRequest, "Debe proporcionar un termino de busqueda", BusinessErrorCodes.CreditNoteSearchTermRequired, [] },
        { "POST", $"/api/notas-credito/{Missing}/anular", new { reason = "x" }, HttpStatusCode.NotFound, "Nota de credito no encontrada o ya IsVoided", BusinessErrorCodes.CreditNoteNotFoundOrAlreadyVoided, [] },
        { "POST", "/api/notas-credito", new { customerId = 1, branchId = 1, invoiceId = 999999, details = Array.Empty<object>() }, HttpStatusCode.BadRequest, "Invoice 999999 no encontrada", BusinessErrorCodes.CreditNoteInvoiceNotFound, [Missing] },
        // Debit notes
        { "GET", $"/api/notas-debito/{Missing}", null, HttpStatusCode.NotFound, "Nota de debito no encontrada", BusinessErrorCodes.DebitNoteNotFound, [] },
        { "GET", "/api/notas-debito/buscar", null, HttpStatusCode.BadRequest, "Debe proporcionar un termino de busqueda", BusinessErrorCodes.DebitNoteSearchTermRequired, [] },
        { "POST", $"/api/notas-debito/{Missing}/anular", new { reason = "x" }, HttpStatusCode.NotFound, "Nota de debito no encontrada o ya IsVoided", BusinessErrorCodes.DebitNoteNotFoundOrAlreadyVoided, [] },
        { "POST", "/api/notas-debito", InvoiceForUnknownCustomer, HttpStatusCode.BadRequest, "Customer 999999 no encontrado", BusinessErrorCodes.CustomerNotFoundById, [Missing] },
        // Quotes
        { "GET", $"/api/quotes/{Missing}", null, HttpStatusCode.NotFound, "Quote not found", BusinessErrorCodes.QuoteNotFound, [] },
        { "GET", $"/api/presupuestos/by-number/{Missing}", null, HttpStatusCode.NotFound, "Quote not found", BusinessErrorCodes.QuoteNotFound, [] },
        { "GET", "/api/quotes/buscar", null, HttpStatusCode.BadRequest, "Search term is required", BusinessErrorCodes.QuoteSearchTermRequired, [] },
        { "POST", $"/api/quotes/{Missing}/anular", new { reason = "x" }, HttpStatusCode.NotFound, "Quote not found or already voided", BusinessErrorCodes.QuoteNotFoundOrAlreadyVoided, [] },
        { "POST", "/api/quotes", InvoiceForUnknownBranch, HttpStatusCode.BadRequest, "Sucursal 999999 no encontrada", BusinessErrorCodes.BranchNotFoundById, [Missing] },
        // Delivery notes
        { "GET", $"/api/delivery-notes/next-number?branchId={Missing}", null, HttpStatusCode.BadRequest, "La sucursal no existe o está inactiva", BusinessErrorCodes.DeliveryNoteBranchNotFound, [] },
        { "GET", "/api/delivery-notes/?page=1&pageSize=20&fromDate=2026-12-31T00:00:00.0000000&toDate=2026-01-01T00:00:00.0000000", null, HttpStatusCode.BadRequest, "La fecha desde no puede ser posterior a la fecha hasta", BusinessErrorCodes.DeliveryNoteSearchRangeInvalid, [] },
        { "POST", "/api/delivery-notes/", new { branchId = 1, customerId = 1, details = Array.Empty<object>() }, HttpStatusCode.BadRequest, "Idempotency-Key es requerido y admite hasta 128 caracteres", BusinessErrorCodes.DeliveryNoteIdempotencyKeyInvalid, [] },
        // Payments
        { "POST", "/api/payments", new { customerId = 1 }, HttpStatusCode.BadRequest, "Idempotency-Key es requerido", BusinessErrorCodes.PaymentIdempotencyKeyRequired, [] },
        { "GET", $"/api/payments/{Missing}?branchId=1", null, HttpStatusCode.NotFound, "Pago no encontrado", BusinessErrorCodes.PaymentNotFound, [] },
        { "GET", $"/api/payments/{Missing}/receipt/pdf", null, HttpStatusCode.NotFound, "Pago no encontrado", BusinessErrorCodes.PaymentNotFound, [] },
        { "GET", "/api/payments/1/receipt/pdf?format=zzz", null, HttpStatusCode.BadRequest, "format debe ser Official o X", BusinessErrorCodes.PaymentReceiptFormatInvalid, [] },
        { "GET", "/api/payments/allocatable-documents", null, HttpStatusCode.BadRequest, "customerId es requerido", BusinessErrorCodes.PaymentCustomerIdRequired, [] },
        { "GET", "/api/payments/allocatable-documents?customerId=1&appliesTo=zzz", null, HttpStatusCode.BadRequest, "AppliesTo debe ser Billing o Budget", BusinessErrorCodes.PaymentAppliesToInvalid, [] },
        { "GET", "/api/payments/search?page=0", null, HttpStatusCode.BadRequest, "Page must be at least 1.", BusinessErrorCodes.PaymentSearchPageInvalid, [] },
        { "POST", $"/api/payments/{Missing}/anular", new { reason = "x" }, HttpStatusCode.NotFound, "Pago no encontrado", BusinessErrorCodes.PaymentNotFound, [] },
        // Payment allocations
        { "POST", $"/api/payments/{Missing}/allocations", new { allocations = Array.Empty<object>() }, HttpStatusCode.BadRequest, "Debe indicar al menos una imputación", BusinessErrorCodes.AllocationRequired, [] },
        { "POST", $"/api/payments/{Missing}/allocations", new { allocations = new[] { new { documentKind = "Invoice", documentId = 1, amount = 1m } } }, HttpStatusCode.NotFound, "Pago no encontrado", BusinessErrorCodes.PaymentNotFound, [] },
        { "POST", $"/api/payments/{Missing}/allocations/1/reverse", new { reason = "" }, HttpStatusCode.BadRequest, "El motivo es requerido", BusinessErrorCodes.AllocationReasonRequired, [] },
        { "POST", $"/api/payments/{Missing}/allocations/1/reverse", new { reason = "x" }, HttpStatusCode.NotFound, "Imputación no encontrada", BusinessErrorCodes.AllocationNotFound, [] },
        // Receivables
        { "GET", "/api/receivables/zzz/1", null, HttpStatusCode.BadRequest, "Tipo de comprobante no válido: zzz", BusinessErrorCodes.ReceivableKindInvalid, ["zzz"] },
        { "GET", $"/api/receivables/Invoice/{Missing}", null, HttpStatusCode.NotFound, "Comprobante no encontrado", BusinessErrorCodes.ReceivableNotFound, [] },
        // Current account
        { "GET", $"/api/current-accounts/{Missing}", null, HttpStatusCode.NotFound, "Cliente no encontrado", BusinessErrorCodes.CurrentAccountCustomerNotFound, [] },
        { "GET", $"/api/current-accounts/{Missing}/movements", null, HttpStatusCode.NotFound, "Cliente no encontrado", BusinessErrorCodes.CurrentAccountCustomerNotFound, [] },
        { "GET", "/api/current-accounts/1/movements?line=7", null, HttpStatusCode.BadRequest, "El filtro 'line' debe ser 1 (Billing) o 2 (Budget)", BusinessErrorCodes.CurrentAccountLineInvalid, [] },
        { "GET", "/api/current-accounts/1/movements/range?dateFrom=2026-02-01&dateTo=2026-01-01&line=7", null, HttpStatusCode.BadRequest, "El filtro 'line' debe ser 1 (Billing) o 2 (Budget)", BusinessErrorCodes.CurrentAccountLineInvalid, [] },
        // Stock
        { "GET", "/api/stock/buscar", null, HttpStatusCode.BadRequest, "Debe proporcionar un termino de busqueda", BusinessErrorCodes.StockSearchTermRequired, [] }
    };

    [Theory]
    [MemberData(nameof(Cases))]
    public async Task BusinessError_HasItsCode_AndTheUnchangedSpanishText(
        string method, string url, object? body, HttpStatusCode status, string error, string code, string[] parameters)
    {
        using var request = new HttpRequestMessage(new HttpMethod(method), url);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        using var response = await _client.SendAsync(request);

        var text = await response.Content.ReadAsStringAsync();
        response.StatusCode.Should().Be(status, text);
        var json = JsonDocument.Parse(text).RootElement;
        json.GetProperty("error").GetString().Should().Be(error);
        json.GetProperty("code").GetString().Should().Be(code);
        if (parameters.Length == 0)
        {
            json.TryGetProperty("parameters", out _).Should().BeFalse("a message without values carries no parameters");
        }
        else
        {
            json.GetProperty("parameters").EnumerateArray().Select(item => item.GetString()).Should().Equal(parameters);
        }
    }

    [Fact]
    public async Task CurrentAccountRangeGuardrail_KeepsItsCode_AndTheExistingFields()
    {
        var response = await _client.GetAsync("/api/current-accounts/1/movements/range?dateFrom=2026-02-01&dateTo=2026-01-01");

        var text = await response.Content.ReadAsStringAsync();
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest, text);
        var json = JsonDocument.Parse(text).RootElement;
        json.GetProperty("code").GetString().Should().Be("INVALID_RANGE").And.Be(BusinessErrorCodes.CurrentAccountInvalidRange);
        json.GetProperty("message").GetString().Should().Be("dateTo must be greater than or equal to dateFrom");
        json.GetProperty("guardrailMode").GetString().Should().Be("rejected");
        json.GetProperty("rangeDays").GetInt32().Should().BeLessThanOrEqualTo(0);
    }

    [Fact]
    public async Task PaymentWithoutIdempotencyKeyHeader_ForAnEmptyBody_HasNoParametersAndOnlyTheDocumentedFields()
    {
        var response = await _client.PostAsync("/api/payments", new StringContent("{}", Encoding.UTF8, "application/json"));

        var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
        json.EnumerateObject().Select(property => property.Name).Should().BeEquivalentTo("error", "code");
    }
}
