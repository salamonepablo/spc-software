using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using FluentAssertions;
using SPC.Tests.Infrastructure;

namespace SPC.Tests.Integration;

/// <summary>
/// Printing of invoices, credit notes, debit notes and quotes from the Web (document printing S2, S7): the /print proxy
/// routes stream the API PDF, a refused print shows the translated API error, and the screens show the print link
/// (or the reason when a fiscal document has no CAE).
/// </summary>
public sealed class WebDocumentPrintTests : IDisposable
{
    private readonly SpcWebFrontendFactory _factory = new();
    private readonly List<IDisposable> _disposables = [];

    public void Dispose()
    {
        _disposables.ForEach(disposable => disposable.Dispose());
        _factory.Dispose();
    }

    private async Task<HttpClient> SignedInBrowserAsync(string language)
    {
        _factory.Api.OnJson("POST", "/api/auth/login", StubApiHandler.Tokens("Admin", preferredLanguage: language));
        _factory.Api.OnJson("GET", "/api/auth/me", new
        {
            id = "user-1", userName = "ana", displayName = "Ana Pérez", roles = new[] { "Admin" },
            mustChangePassword = false, twoFactorEnabled = false, preferredLanguage = language
        });
        var browser = _factory.CreateBrowser();
        _disposables.Add(browser);

        var page = await browser.GetStringAsync("/login");
        var response = await browser.PostAsync("/login", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Input.UserName"] = "ana",
            ["Input.Password"] = "Secreta12345",
            ["__RequestVerificationToken"] = HtmlForms.AntiforgeryToken(page),
            ["_handler"] = "login"
        }));
        response.StatusCode.Should().Be(HttpStatusCode.Redirect);
        return browser;
    }

    private static async Task<string> GetHtmlAsync(HttpClient browser, string path) =>
        WebUtility.HtmlDecode(await browser.GetStringAsync(path));

    private static HttpResponseMessage Pdf(byte[] pdf, string disposition)
    {
        var content = new ByteArrayContent(pdf);
        content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/pdf");
        content.Headers.ContentDisposition = System.Net.Http.Headers.ContentDispositionHeaderValue.Parse(disposition);
        return new HttpResponseMessage(HttpStatusCode.OK) { Content = content };
    }

    [Theory]
    [InlineData("/print/invoices/5")]
    [InlineData("/print/credit-notes/5")]
    [InlineData("/print/debit-notes/5")]
    [InlineData("/print/quotes/5")]
    public async Task PrintRoute_Anonymous_RedirectsToLogin(string path)
    {
        using var browser = _factory.CreateBrowser();

        var response = await browser.GetAsync(path);

        response.StatusCode.Should().Be(HttpStatusCode.Redirect);
        response.Headers.Location!.OriginalString.Should().Contain("/login?returnUrl=");
        _factory.Api.Requests.Should().BeEmpty();
    }

    [Theory]
    [InlineData("/print/invoices/5", "/api/invoices/5/pdf", "inline; filename=factura-5.pdf")]
    [InlineData("/print/invoices/5?download=true", "/api/invoices/5/pdf/download", "attachment; filename=factura-5.pdf")]
    [InlineData("/print/credit-notes/5", "/api/notas-credito/5/pdf", "inline; filename=nc-5.pdf")]
    [InlineData("/print/credit-notes/5?download=true", "/api/notas-credito/5/pdf/download", "attachment; filename=nc-5.pdf")]
    [InlineData("/print/debit-notes/5", "/api/notas-debito/5/pdf", "inline; filename=nd-5.pdf")]
    [InlineData("/print/debit-notes/5?download=true", "/api/notas-debito/5/pdf/download", "attachment; filename=nd-5.pdf")]
    [InlineData("/print/quotes/5", "/api/quotes/5/pdf", "inline; filename=presupuesto-5.pdf")]
    [InlineData("/print/quotes/5?download=true", "/api/quotes/5/pdf/download", "attachment; filename=presupuesto-5.pdf")]
    public async Task PrintRoute_Authenticated_StreamsApiPdfWithBearerToken(string path, string apiPath, string disposition)
    {
        var pdf = Encoding.ASCII.GetBytes("%PDF-1.7 test");
        _factory.Api.On("GET", apiPath, _ => Pdf(pdf, disposition));
        using var browser = await SignedInBrowserAsync("es-AR");

        var response = await browser.GetAsync(path);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/pdf");
        response.Content.Headers.ContentDisposition!.ToString().Should().Be(disposition);
        (await response.Content.ReadAsByteArrayAsync()).Should().Equal(pdf);
        _factory.Api.Requests.Single(r => r.Path == apiPath).Authorization.Should().Be("Bearer access-1");
    }

    [Theory]
    [InlineData("/print/invoices/5", "/api/invoices/5/pdf", "invoices.print_requires_cae", "es-AR", "No se puede imprimir la factura: no tiene CAE.")]
    [InlineData("/print/invoices/5", "/api/invoices/5/pdf", "invoices.print_requires_cae", "en-US", "The invoice cannot be printed: it has no CAE.")]
    [InlineData("/print/credit-notes/5?download=true", "/api/notas-credito/5/pdf/download", "credit_notes.print_requires_cae", "es-AR", "No se puede imprimir la nota de crédito: no tiene CAE.")]
    [InlineData("/print/credit-notes/5", "/api/notas-credito/5/pdf", "credit_notes.print_requires_cae", "en-US", "The credit note cannot be printed: it has no CAE.")]
    [InlineData("/print/debit-notes/5", "/api/notas-debito/5/pdf", "debit_notes.print_requires_cae", "es-AR", "No se puede imprimir la nota de débito: no tiene CAE.")]
    [InlineData("/print/debit-notes/5", "/api/notas-debito/5/pdf", "debit_notes.print_requires_cae", "en-US", "The debit note cannot be printed: it has no CAE.")]
    public async Task PrintRoute_ApiConflict_ShowsTranslatedErrorPageInsteadOfPdf(string path, string apiPath, string code, string language, string expected)
    {
        _factory.Api.OnJson("GET", apiPath, new { error = "texto de la API", code }, HttpStatusCode.Conflict);
        using var browser = await SignedInBrowserAsync(language);

        var response = await browser.GetAsync(path);
        var html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        response.Content.Headers.ContentType!.MediaType.Should().Be("text/html");
        response.Headers.Contains("Content-Security-Policy").Should().BeTrue();
        html.Should().Contain(expected).And.NotContain("texto de la API").And.NotContain("%PDF");
        html.Should().Contain($"<html lang=\"{language[..2]}\"").And.Contain("<a href=");
    }

    [Theory]
    [InlineData("/print/quotes/5", "/api/quotes/5/pdf", "es-AR", "El documento no existe.")]
    [InlineData("/print/quotes/5", "/api/quotes/5/pdf", "en-US", "The document does not exist.")]
    public async Task PrintRoute_ApiNotFound_ShowsNotFoundPage(string path, string apiPath, string language, string expected)
    {
        _factory.Api.OnJson("GET", apiPath, new { }, HttpStatusCode.NotFound);
        using var browser = await SignedInBrowserAsync(language);

        var response = await browser.GetAsync(path);
        var html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        response.Content.Headers.ContentType!.MediaType.Should().Be("text/html");
        html.Should().Contain(expected);
    }

    private static readonly object[] NoLines = [];

    private void StubInvoices()
    {
        object Invoice(int id, int number, bool withCae) => new
        {
            id, invoiceType = "A", pointOfSale = 2, invoiceNumber = number, numeroCompleto = $"A 0002-{number:D8}",
            invoiceDate = new DateTime(2026, 3, 5), customerId = 3, customerCompanyName = "Ferretería Norte",
            customerCUIT = "30-12345678-9", total = 1234.56m, cae = withCae ? "70123456789012" : null, tieneCAE = withCae,
            isVoided = false, details = NoLines
        };

        _factory.Api.OnJson("GET", "/api/invoices", new[] { Invoice(7, 15, true), Invoice(8, 16, false) });
        _factory.Api.OnJson("GET", "/api/invoices/resumen", new { totalInvoices = 2, invoicesHoy = 0, invoicesMes = 0, montoHoy = 0m, montoMes = 0m, montoAnio = 0m });
        _factory.Api.OnJson("GET", "/api/invoices/count", new { total = 2 });
        _factory.Api.OnJson("GET", "/api/invoices/by-document/A/15", Invoice(7, 15, true));
        _factory.Api.OnJson("GET", "/api/invoices/by-document/A/16", Invoice(8, 16, false));
    }

    private static readonly Regex DisabledPrintButton = new("<button[^>]*\\bdisabled\\b[^>]*>\\s*(Imprimir|Print)\\s*</button>", RegexOptions.Compiled);

    [Theory]
    [InlineData("es-AR", "Imprimir", "No se puede imprimir: no tiene CAE")]
    [InlineData("en-US", "Print", "Cannot print: no CAE")]
    public async Task InvoiceModal_WithCae_ShowsPrintLink_WithoutCae_ShowsDisabledReason(string language, string label, string reason)
    {
        StubInvoices();
        using var browser = await SignedInBrowserAsync(language);

        var withCae = await GetHtmlAsync(browser, "/invoices/A/2/15");
        var withoutCae = await GetHtmlAsync(browser, "/invoices/A/2/16");

        withCae.Should().Contain("href=\"/print/invoices/7\"").And.Contain($">{label}</a>").And.Contain("target=\"_blank\"")
            .And.NotContain(reason);
        withCae.Should().MatchRegex($"<a[^>]*href=\"/print/invoices/7\"[^>]*aria-label=\"[^\"]*A 0002-00000015");
        withoutCae.Should().NotContain("/print/invoices/8").And.Contain(reason);
        DisabledPrintButton.Matches(withoutCae).Count.Should().BeGreaterThan(0);
        withoutCae.Should().MatchRegex($"title=\"{reason}\"");
    }

    [Theory]
    [InlineData("es-AR", "Imprimir", "No se puede imprimir: no tiene CAE")]
    [InlineData("en-US", "Print", "Cannot print: no CAE")]
    public async Task InvoiceList_RowsShowPrintLinkOrDisabledReasonByCae(string language, string label, string reason)
    {
        StubInvoices();
        using var browser = await SignedInBrowserAsync(language);

        var html = await GetHtmlAsync(browser, "/invoices");

        html.Should().Contain("href=\"/print/invoices/7\"").And.Contain($">{label}</a>")
            .And.NotContain("/print/invoices/8").And.Contain($"title=\"{reason}\"");
        DisabledPrintButton.Matches(html).Count.Should().Be(1);
    }

    private void StubNotes()
    {
        object[] lines = [new { itemNumber = 1, productCode = "P-1", productDescription = "Tornillo", quantity = 2m, unitPrice = 1000m, subtotal = 2000m }];
        object Credit(int id, long number, string? cae) => new
        {
            id, voucherType = "A", pointOfSale = 2, creditNoteNumber = number, creditNoteDate = new DateTime(2026, 3, 5),
            customerName = "Ferretería Norte", customerCUIT = "30-12345678-9", subtotal = 2000m, vatAmount = 420m, total = 2420m,
            cae, isVoided = false, details = lines
        };
        object Debit(int id, long number, string? cae) => new
        {
            id, voucherType = "B", pointOfSale = 3, debitNoteNumber = number, debitNoteDate = new DateTime(2026, 3, 5),
            customerName = "Ferretería Norte", customerCUIT = "30-12345678-9", subtotal = 2000m, vatAmount = 420m, total = 2420m,
            cae, isVoided = false, details = lines
        };

        _factory.Api.OnJson("GET", "/api/notas-credito/number/8001", Credit(5, 8001, "70123456789012"));
        _factory.Api.OnJson("GET", "/api/notas-credito/number/8002", Credit(6, 8002, null));
        _factory.Api.OnJson("GET", "/api/notas-debito/number/8101", Debit(15, 8101, "70123456789012"));
        _factory.Api.OnJson("GET", "/api/notas-debito/number/8102", Debit(16, 8102, null));
        _factory.Api.OnJson("GET", "/api/documents/balance", new { });
    }

    [Theory]
    [InlineData("es-AR", "Imprimir", "No se puede imprimir: no tiene CAE")]
    [InlineData("en-US", "Print", "Cannot print: no CAE")]
    public async Task NoteDetails_WithCae_ShowPrintLink_WithoutCae_ShowDisabledReason(string language, string label, string reason)
    {
        StubNotes();
        using var browser = await SignedInBrowserAsync(language);

        var credit = await GetHtmlAsync(browser, "/notas-credito/8001");
        var creditNoCae = await GetHtmlAsync(browser, "/notas-credito/8002");
        var debit = await GetHtmlAsync(browser, "/notas-debito/8101");
        var debitNoCae = await GetHtmlAsync(browser, "/notas-debito/8102");

        credit.Should().Contain("href=\"/print/credit-notes/5\"").And.Contain($">{label}</a>").And.Contain("target=\"_blank\"").And.NotContain(reason);
        creditNoCae.Should().NotContain("/print/credit-notes/").And.Contain($"title=\"{reason}\"");
        DisabledPrintButton.Matches(creditNoCae).Count.Should().Be(1);
        debit.Should().Contain("href=\"/print/debit-notes/15\"").And.Contain($">{label}</a>").And.Contain("target=\"_blank\"").And.NotContain(reason);
        debitNoCae.Should().NotContain("/print/debit-notes/").And.Contain($"title=\"{reason}\"");
        DisabledPrintButton.Matches(debitNoCae).Count.Should().Be(1);
    }

    [Theory]
    [InlineData("es-AR", "Imprimir")]
    [InlineData("en-US", "Print")]
    public async Task QuoteModalAndList_ShowPrintLinkWithoutNeedingCae(string language, string label)
    {
        _factory.Api.OnJson("GET", "/api/quotes/resumen", new { montoHoy = 0m, quotesHoy = 0, montoMes = 0m, quotesMes = 0, montoAnio = 0m, totalQuotes = 1 });
        var quote = new
        {
            id = 9, branchId = 1, quoteNumber = 55, numeroCompleto = "0003-00000055", quoteDate = "2026-12-23T00:00:00",
            customerId = 1, customerName = "Acme SA", subtotal = 1000m, discountPercent = 0m, discountAmount = 0m, total = 1234.56m,
            isVoided = false, itemCount = 1, details = NoLines
        };
        _factory.Api.OnJson("GET", "/api/quotes", new[] { quote });
        _factory.Api.OnJson("GET", "/api/quotes/by-number/55", quote);
        using var browser = await SignedInBrowserAsync(language);

        var list = await GetHtmlAsync(browser, "/quotes");
        var modal = await GetHtmlAsync(browser, "/quotes/55");

        list.Should().Contain("href=\"/print/quotes/9\"").And.Contain($">{label}</a>").And.Contain("target=\"_blank\"");
        modal.Should().Contain("href=\"/print/quotes/9\"").And.Contain($">{label}</a>").And.Contain("target=\"_blank\"");
        modal.Should().MatchRegex("<a[^>]*href=\"/print/quotes/9\"[^>]*aria-label=\"[^\"]*55");
        DisabledPrintButton.Matches(list + modal).Should().BeEmpty();
    }
}
