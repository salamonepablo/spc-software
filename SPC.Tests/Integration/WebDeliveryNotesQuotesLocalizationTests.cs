using System.Net;
using FluentAssertions;
using SPC.Tests.Infrastructure;

namespace SPC.Tests.Integration;

/// <summary>
/// Delivery notes and quotes screens in Spanish and English (i18n S1, S4): texts, and dates and amounts following the culture.
/// </summary>
public sealed class WebDeliveryNotesQuotesLocalizationTests : IDisposable
{
    private readonly SpcWebFrontendFactory _factory = new();
    private readonly List<IDisposable> _disposables = [];

    public void Dispose()
    {
        _disposables.ForEach(disposable => disposable.Dispose());
        _factory.Dispose();
    }

    private async Task<HttpClient> SignedInBrowserAsync()
    {
        _factory.Api.OnJson("POST", "/api/auth/login", StubApiHandler.Tokens("Admin"));
        _factory.Api.OnJson("GET", "/api/auth/me", new
        {
            id = "user-1", userName = "ana", displayName = "Ana Pérez", roles = new[] { "Admin" },
            mustChangePassword = false, twoFactorEnabled = false, preferredLanguage = (string?)null
        });
        _factory.Api.OnJson("GET", "/api/sucursales", new[] { new { id = 1, code = "CE", name = "Central", pointOfSale = 3 } });
        _factory.Api.OnJson("GET", "/api/vendedores", new[] { new { id = 1, firstName = "Luis", lastName = "Gómez", name = "Luis Gómez" } });
        _factory.Api.OnJson("GET", "/api/delivery-notes/next-number", new { nextNumber = 41 });
        _factory.Api.OnJson("GET", "/api/delivery-notes/", new
        {
            page = 1, pageSize = 20, totalCount = 1,
            items = new[] { new { id = 7, branchId = 1, deliveryNoteNumber = 40, deliveryNoteDate = "2026-12-23T00:00:00", customerId = 1, customerName = "Acme SA", invoiceNumber = 12 } }
        });
        _factory.Api.OnJson("GET", "/api/delivery-notes/7", new
        {
            id = 7, branchId = 1, branchName = "Central", deliveryNoteNumber = 40, deliveryNoteDate = "2026-12-23T00:00:00",
            customerId = 1, customerName = "Acme SA", customerTaxId = "30-1", invoiceId = 5, invoiceType = "A",
            originalInvoicePointOfSale = 3, invoiceNumber = 12, originalInvoiceBranchId = 1,
            details = new[] { new { itemNumber = 1, productId = 1, productCode = "P1", productDescription = "Tornillo", quantity = 3 } }
        });
        _factory.Api.OnJson("GET", "/api/quotes/resumen", new { montoHoy = 1500m, quotesHoy = 2, montoMes = 3000m, quotesMes = 4, montoAnio = 9000m, totalQuotes = 1234 });
        _factory.Api.OnJson("GET", "/api/quotes", new[]
        {
            new { id = 9, branchId = 1, quoteNumber = 55, numeroCompleto = "0003-00000055", quoteDate = "2026-12-23T00:00:00",
                  customerId = 1, customerName = "Acme SA", subtotal = 1000m, discountPercent = 0m, discountAmount = 0m, total = 1234.56m, isVoided = false, itemCount = 1 }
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

    private static async Task<string> GetHtmlAsync(HttpClient browser, string path, string language)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.TryAddWithoutValidation("Accept-Language", language);
        using var response = await browser.SendAsync(request);
        response.StatusCode.Should().Be(HttpStatusCode.OK, path);
        return WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
    }

    // ---- Delivery notes ----

    [Fact]
    public async Task DeliveryNoteList_InSpanish_ShowsSpanishTextsAndArgentineDate()
    {
        var html = await GetHtmlAsync(await SignedInBrowserAsync(), "/delivery-notes", "es-AR");

        html.Should().Contain("<title>Remitos - SPC</title>").And.Contain(">Remitos</h3>").And.Contain(">Nuevo remito</a>")
            .And.Contain("placeholder=\"Buscar por número o cliente\"").And.Contain(">Buscar</button>")
            .And.Contain(">Número</th>").And.Contain(">Fecha</th>").And.Contain(">Cliente</th>").And.Contain(">Factura</th>")
            .And.Contain(">Ver</a>").And.Contain("1 remitos").And.Contain(">Anterior</button>").And.Contain(">Siguiente</button>")
            .And.Contain("<td>23/12/2026</td>");
    }

    [Fact]
    public async Task DeliveryNoteList_InEnglish_ShowsEnglishTextsAndUsDate()
    {
        var html = await GetHtmlAsync(await SignedInBrowserAsync(), "/delivery-notes", "en-US");

        html.Should().Contain("<title>Delivery notes - SPC</title>").And.Contain(">Delivery notes</h3>").And.Contain(">New delivery note</a>")
            .And.Contain("placeholder=\"Search by number or customer\"").And.Contain(">Search</button>")
            .And.Contain(">Number</th>").And.Contain(">Date</th>").And.Contain(">Customer</th>").And.Contain(">Invoice</th>")
            .And.Contain(">View</a>").And.Contain("1 delivery notes").And.Contain(">Previous</button>").And.Contain(">Next</button>")
            .And.Contain("<td>12/23/2026</td>")
            .And.NotContain("Nuevo remito").And.NotContain("Anterior");
    }

    [Fact]
    public async Task DeliveryNoteCreate_InSpanish_ShowsSpanishTexts()
    {
        var html = await GetHtmlAsync(await SignedInBrowserAsync(), "/delivery-notes/new", "es-AR");

        html.Should().Contain("<title>Nuevo remito - SPC</title>").And.Contain(">Nuevo remito</h3>").And.Contain(">Volver</a>")
            .And.Contain(">Datos del remito</div>").And.Contain(">Sucursal</label>").And.Contain(">Número manual (opcional)</label>")
            .And.Contain(">Número sugerido (orientativo)</label>").And.Contain(">Cliente</label>").And.Contain(">Vendedor</label>")
            .And.Contain("placeholder=\"Buscar cliente...\"").And.Contain(">Agregar producto</button>").And.Contain(">Ajustar stock</label>")
            .And.Contain(">Dirección de entrega</label>").And.Contain(">Guardar remito</button>");
    }

    [Fact]
    public async Task DeliveryNoteCreate_InEnglish_ShowsEnglishTexts()
    {
        var html = await GetHtmlAsync(await SignedInBrowserAsync(), "/delivery-notes/new", "en-US");

        html.Should().Contain("<title>New delivery note - SPC</title>").And.Contain(">New delivery note</h3>").And.Contain(">Back</a>")
            .And.Contain(">Delivery note details</div>").And.Contain(">Branch</label>").And.Contain(">Manual number (optional)</label>")
            .And.Contain(">Suggested number (for reference)</label>").And.Contain(">Customer</label>").And.Contain(">Sales rep</label>")
            .And.Contain("placeholder=\"Search customer...\"").And.Contain(">Add product</button>").And.Contain(">Adjust stock</label>")
            .And.Contain(">Delivery address</label>").And.Contain(">Save delivery note</button>")
            .And.NotContain("Guardar remito").And.NotContain("Sucursal");
    }

    [Fact]
    public async Task DeliveryNoteDetail_InSpanish_ShowsSpanishTextsAndArgentineDate()
    {
        var html = await GetHtmlAsync(await SignedInBrowserAsync(), "/delivery-notes/7", "es-AR");

        html.Should().Contain("<title>Detalle de remito - SPC</title>").And.Contain(">Remito 40</h3>")
            .And.Contain(">Ver / reimprimir PDF</a>").And.Contain(">Descargar PDF</a>").And.Contain(">Registrar pago</a>")
            .And.Contain(">Datos guardados</div>").And.Contain("<b>Fecha:</b> 23/12/2026").And.Contain("<b>Sucursal:</b>")
            .And.Contain("<b>Unidad de negocio:</b>").And.Contain(">Artículo</th>").And.Contain(">Cantidad</th>");
    }

    [Fact]
    public async Task DeliveryNoteDetail_InEnglish_ShowsEnglishTextsAndUsDate()
    {
        var html = await GetHtmlAsync(await SignedInBrowserAsync(), "/delivery-notes/7", "en-US");

        html.Should().Contain("<title>Delivery note details - SPC</title>").And.Contain(">Delivery note 40</h3>")
            .And.Contain(">View / reprint PDF</a>").And.Contain(">Download PDF</a>").And.Contain(">Register payment</a>")
            .And.Contain(">Saved data</div>").And.Contain("<b>Date:</b> 12/23/2026").And.Contain("<b>Branch:</b>")
            .And.Contain("<b>Business unit:</b>").And.Contain(">Item</th>").And.Contain(">Quantity</th>")
            .And.NotContain("Descargar");
    }

    // ---- Quotes ----

    [Fact]
    public async Task QuoteList_InSpanish_ShowsSpanishTextsArgentineDateAndAmounts()
    {
        var html = await GetHtmlAsync(await SignedInBrowserAsync(), "/quotes", "es-AR");

        html.Should().Contain("<title>Presupuestos - SPC</title>").And.Contain(">Presupuestos</h3>").And.Contain("+ Nuevo Presupuesto")
            .And.Contain("2 presupuestos").And.Contain("placeholder=\"Buscar por número o cliente...\"").And.Contain(">Desde</span>")
            .And.Contain(">Hasta</span>").And.Contain(">Estado</th>").And.Contain(">Acciones</th>")
            .And.Contain("<td>23/12/2026</td>").And.Contain(">Vigente</span>").And.Contain("1.234,56")
            .And.Contain("Total histórico").And.Contain(">Número</th>").And.NotContain("Total Historico").And.NotContain(">Numero</th>");
    }

    [Fact]
    public async Task QuoteList_InEnglish_ShowsEnglishTextsUsDateAndAmounts()
    {
        var html = await GetHtmlAsync(await SignedInBrowserAsync(), "/quotes", "en-US");

        html.Should().Contain("<title>Quotes - SPC</title>").And.Contain(">Quotes</h3>").And.Contain("+ New quote")
            .And.Contain("2 quotes").And.Contain("placeholder=\"Search by number or customer...\"").And.Contain(">From</span>")
            .And.Contain(">To</span>").And.Contain(">Status</th>").And.Contain(">Actions</th>")
            .And.Contain("<td>12/23/2026</td>").And.Contain(">Active</span>").And.Contain("1,234.56")
            .And.NotContain("Vigente").And.NotContain("Filtrar");
    }

    [Fact]
    public async Task QuoteCreate_InSpanish_ShowsSpanishTexts()
    {
        var html = await GetHtmlAsync(await SignedInBrowserAsync(), "/quotes/new", "es-AR");

        html.Should().Contain("<title>Nuevo Presupuesto - SPC</title>").And.Contain(">Nuevo Presupuesto</h3>").And.Contain(">Cancelar</button>")
            .And.Contain(">Datos del Presupuesto</h5>").And.Contain(">Sucursal</label>").And.Contain(">Descuento General (%)</label>")
            .And.Contain(">Unidad de Negocio</label>").And.Contain("placeholder=\"Opcional\"").And.Contain("+ Agregar ítem").And.NotContain("Agregar Item")
            .And.Contain("No hay ítems agregados. Haga clic en \"Agregar ítem\" para comenzar.").And.NotContain("No hay items")
            .And.Contain("saldo en la línea de presupuestos de la cuenta corriente").And.NotContain("linea de Presupuestos")
            .And.Contain(">Totales (IVA Incluido)</h5>").And.Contain("placeholder=\"Notas adicionales (opcional)\"")
            .And.Contain("Guardar Presupuesto");
    }

    [Fact]
    public async Task QuoteCreate_InEnglish_ShowsEnglishTexts()
    {
        var html = await GetHtmlAsync(await SignedInBrowserAsync(), "/quotes/new", "en-US");

        html.Should().Contain("<title>New quote - SPC</title>").And.Contain(">New quote</h3>").And.Contain(">Cancel</button>")
            .And.Contain(">Quote details</h5>").And.Contain(">Branch</label>").And.Contain(">General discount (%)</label>")
            .And.Contain(">Business unit</label>").And.Contain("placeholder=\"Optional\"").And.Contain("+ Add item")
            .And.Contain(">Totals (VAT included)</h5>").And.Contain("placeholder=\"Additional notes (optional)\"")
            .And.Contain("Save quote").And.Contain("title=\"Ctrl+Enter to save\"")
            .And.NotContain("Guardar Presupuesto").And.NotContain("Opcional");
    }
}
