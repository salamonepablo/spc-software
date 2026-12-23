using System.Net;
using FluentAssertions;
using SPC.Tests.Infrastructure;

namespace SPC.Tests.Integration;

/// <summary>
/// Invoices, credit notes and debit notes screens in Spanish and English (i18n S1, S4): texts per language and
/// dates and amounts formatted with the culture of the user.
/// </summary>
public sealed class WebInvoicesLocalizationTests : IDisposable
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

    // Spaces of the currency format may be non-breaking: compare with plain spaces.
    private static async Task<string> GetHtmlAsync(HttpClient browser, string path) =>
        WebUtility.HtmlDecode(await browser.GetStringAsync(path)).Replace(' ', ' ').Replace(' ', ' ');

    private void StubInvoices()
    {
        _factory.Api.OnJson("GET", "/api/invoices", new[]
        {
            new
            {
                id = 7, invoiceType = "A", pointOfSale = 2, invoiceNumber = 15, numeroCompleto = "A 0002-00000015",
                invoiceDate = new DateTime(2026, 3, 5), customerId = 3, customerCompanyName = "Ferretería Norte",
                customerCUIT = "30-12345678-9", total = 1234.56m, cae = "70123456789012", tieneCAE = true, isVoided = false
            }
        });
        _factory.Api.OnJson("GET", "/api/invoices/resumen", new
        {
            totalInvoices = 1234, invoicesHoy = 2, invoicesMes = 9, montoHoy = 1500m, montoMes = 9000m, montoAnio = 99000m
        });
        _factory.Api.OnJson("GET", "/api/invoices/count", new { total = 1 });
    }

    private void StubNewInvoiceLookups()
    {
        _factory.Api.OnJson("GET", "/api/vendedores", new[] { new { id = 1, firstName = "Luis", name = "Luis Gómez" } });
        _factory.Api.OnJson("GET", "/api/sucursales", new[] { new { id = 1, code = "CEN", name = "Central", pointOfSale = 2 } });
    }

    private void StubNotes()
    {
        object[] lines =
        [
            new { itemNumber = 1, productCode = "P-1", productDescription = "Tornillo", quantity = 2m, unitPrice = 1000m, subtotal = 2000m }
        ];
        _factory.Api.OnJson("GET", "/api/notas-credito/number/8001", new
        {
            id = 5, voucherType = "A", pointOfSale = 2, creditNoteNumber = 8001, creditNoteDate = new DateTime(2026, 3, 5),
            customerName = "Ferretería Norte", customerCUIT = "30-12345678-9", subtotal = 2000m, vatAmount = 420m,
            iibbAmount = 0m, discountAmount = 0m, total = 2420m, isVoided = true, details = lines
        });
        _factory.Api.OnJson("GET", "/api/notas-debito/number/8101", new
        {
            id = 6, voucherType = "B", pointOfSale = 3, debitNoteNumber = 8101, debitNoteDate = new DateTime(2026, 3, 5),
            customerName = "Ferretería Norte", customerCUIT = "30-12345678-9", subtotal = 2000m, vatAmount = 420m,
            iibbAmount = 0m, discountAmount = 0m, total = 2420m, isVoided = false, details = lines
        });
    }

    [Fact]
    public async Task InvoiceList_InSpanish_ShowsSpanishTextsAndArgentineFormats()
    {
        StubInvoices();
        using var browser = await SignedInBrowserAsync("es-AR");

        var html = await GetHtmlAsync(browser, "/invoices");

        html.Should().Contain("<title>Facturas - SPC</title>").And.Contain(">Facturas</h3>")
            .And.Contain("1 facturas en el sistema").And.Contain(">Hoy</h6>").And.Contain(">Este mes</h6>")
            .And.Contain("Buscar por número, cliente o CUIT...").And.Contain(">Desde</span>").And.Contain(">Hasta</span>")
            .And.Contain(">Cliente</th>").And.Contain(">Estado</th>").And.Contain(">Acciones</th>")
            .And.Contain("Ferretería Norte")
            .And.Contain(">5/3/2026</td>").And.Contain("1.234,56")
            .And.NotContain("Invoices");
    }

    [Fact]
    public async Task InvoiceList_InEnglish_ShowsEnglishTextsAndUsFormats()
    {
        StubInvoices();
        using var browser = await SignedInBrowserAsync("en-US");

        var html = await GetHtmlAsync(browser, "/invoices");

        html.Should().Contain("<title>Invoices - SPC</title>").And.Contain(">Invoices</h3>")
            .And.Contain("1 invoices in the system").And.Contain(">Today</h6>").And.Contain(">This month</h6>")
            .And.Contain("Search by number, customer or CUIT...").And.Contain(">From</span>").And.Contain(">To</span>")
            .And.Contain(">Customer</th>").And.Contain(">Status</th>").And.Contain(">Actions</th>").And.Contain(">CAE</th>")
            .And.Contain("Ferretería Norte")
            .And.Contain(">3/5/2026</td>").And.Contain("1,234.56")
            .And.NotContain("Facturas").And.NotContain("Buscar").And.NotContain(">Hoy<");
    }

    [Theory]
    [InlineData("es-AR", "<title>Nueva factura - SPC</title>", ">Datos de la factura</h5>", ">Condición de venta</label>", ">Totales</h5>", "No hay ítems agregados", "Guardar factura", "Factura B:")]
    [InlineData("en-US", "<title>New invoice - SPC</title>", ">Invoice details</h5>", ">Sales condition</label>", ">Totals</h5>", "No items added", "Save invoice", "Invoice B:")]
    public async Task NewInvoice_IsTranslated(string language, string title, string detailsHeading, string salesCondition,
        string totals, string emptyItems, string saveButton, string typeNote)
    {
        StubNewInvoiceLookups();
        using var browser = await SignedInBrowserAsync(language);

        var html = await GetHtmlAsync(browser, "/invoices/new");

        html.Should().Contain(title).And.Contain(detailsHeading).And.Contain(salesCondition).And.Contain(totals)
            .And.Contain(emptyItems).And.Contain(saveButton).And.Contain(typeNote).And.Contain("Central");
        if (language == "en-US")
        {
            html.Should().NotContain("Nueva").And.NotContain("Guardar").And.NotContain("Totales").And.NotContain("Sin vendedor");
        }
    }

    [Fact]
    public async Task NewInvoice_InEnglish_AmountsUseUsFormat()
    {
        StubNewInvoiceLookups();
        using var browser = await SignedInBrowserAsync("en-US");

        var html = await GetHtmlAsync(browser, "/invoices/new");

        html.Should().Contain("$0.00").And.NotContain("0,00");
    }

    [Fact]
    public async Task CreditNoteDetail_InSpanish_ShowsSpanishTextsAndArgentineFormats()
    {
        StubNotes();
        using var browser = await SignedInBrowserAsync("es-AR");

        var html = await GetHtmlAsync(browser, "/credit-notes/A/2/8001");

        html.Should().Contain("<title>Detalle de nota de crédito - SPC</title>").And.Contain(">Nota de crédito 8001</h3>")
            .And.Contain(">Volver</button>").And.Contain("Comprobante:").And.Contain("NC A 0002-00008001")
            .And.Contain(">Anulada</span>").And.Contain("5/3/2026").And.Contain("2.420,00").And.Contain(">Cantidad</th>")
            .And.Contain(">Precio unitario</th>").And.NotContain("Credit Note");
    }

    [Fact]
    public async Task CreditNoteDetail_InEnglish_ShowsEnglishTextsAndUsFormats()
    {
        StubNotes();
        using var browser = await SignedInBrowserAsync("en-US");

        var html = await GetHtmlAsync(browser, "/credit-notes/A/2/8001");

        html.Should().Contain("<title>Credit note detail - SPC</title>").And.Contain(">Credit note 8001</h3>")
            .And.Contain(">Back</button>").And.Contain("Voucher:").And.Contain("CN A 0002-00008001")
            .And.Contain(">Voided</span>").And.Contain("3/5/2026").And.Contain("2,420.00").And.Contain(">Quantity</th>")
            .And.Contain(">Unit price</th>").And.Contain("VAT:")
            .And.NotContain("Volver").And.NotContain("Anulada").And.NotContain("Nota de");
    }

    [Fact]
    public async Task DebitNoteDetail_InSpanish_ShowsSpanishTextsAndArgentineFormats()
    {
        StubNotes();
        using var browser = await SignedInBrowserAsync("es-AR");

        var html = await GetHtmlAsync(browser, "/debit-notes/B/3/8101");

        html.Should().Contain("<title>Detalle de nota de débito - SPC</title>").And.Contain(">Nota de débito 8101</h3>")
            .And.Contain("ND B 0003-00008101").And.Contain("5/3/2026").And.Contain("2.420,00").And.Contain("IVA:")
            .And.NotContain("Debit Note");
    }

    [Fact]
    public async Task DebitNoteDetail_InEnglish_ShowsEnglishTextsAndUsFormats()
    {
        StubNotes();
        using var browser = await SignedInBrowserAsync("en-US");

        var html = await GetHtmlAsync(browser, "/debit-notes/B/3/8101");

        html.Should().Contain("<title>Debit note detail - SPC</title>").And.Contain(">Debit note 8101</h3>")
            .And.Contain("DN B 0003-00008101").And.Contain("3/5/2026").And.Contain("2,420.00").And.Contain("Customer:")
            .And.Contain("TOTAL:").And.NotContain("Volver").And.NotContain("Nota de").And.NotContain("Cliente");
    }
}
