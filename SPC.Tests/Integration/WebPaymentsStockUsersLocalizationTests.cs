using System.Net;
using FluentAssertions;
using SPC.Tests.Infrastructure;

namespace SPC.Tests.Integration;

/// <summary>
/// Payments, current account, stock and users screens, and the shared payment components shown on invoices, debit
/// notes and quotes, in Spanish and English (i18n S1, S4): texts per language, and dates and amounts formatted with
/// the culture of the user (defect D1: the balance block stayed Spanish in English).
/// </summary>
public sealed class WebPaymentsStockUsersLocalizationTests : IDisposable
{
    // Canonical search URL of the payments list: any other URL is normalized with a redirect.
    private const string PaymentsListUrl =
        "/payments?dateFrom=2026-03-01&dateTo=2026-03-31&status=All&appliesTo=&customerId=&branchId=&paymentNumber=&page=1";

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

    // Spaces of the currency and time formats may be non-breaking: compare with plain spaces.
    private static async Task<string> GetHtmlAsync(HttpClient browser, string path) =>
        WebUtility.HtmlDecode(await browser.GetStringAsync(path)).Replace(' ', ' ').Replace(' ', ' ');

    private void StubPaymentsList()
    {
        _factory.Api.OnJson("GET", "/api/payments/search", new
        {
            dateFrom = new DateTime(2026, 3, 1), dateTo = new DateTime(2026, 3, 31), totalCount = 1, page = 1, pageSize = 25,
            items = new[]
            {
                new
                {
                    id = 12, branchId = 1, branchName = "Central", paymentNumber = 55, paymentDate = new DateTime(2026, 3, 5),
                    customerId = 3, customerName = "Ferretería Norte", totalAmount = 1234.56m, appliesTo = "Billing", isVoided = false
                }
            }
        });
        _factory.Api.OnJson("GET", "/api/clientes/all", new[] { new { id = 3, companyName = "Ferretería Norte" } });
        _factory.Api.OnJson("GET", "/api/sucursales", new[] { new { id = 1, code = "CEN", name = "Central", pointOfSale = 2 } });
    }

    private void StubNewPayment()
    {
        _factory.Api.OnJson("GET", "/api/sucursales", new[] { new { id = 1, code = "CEN", name = "Central", pointOfSale = 2 } });
        _factory.Api.OnJson("GET", "/api/payment-methods", new[] { new { id = 1, code = "EF", description = "Efectivo", requiresDetail = false } });
        _factory.Api.OnJson("GET", "/api/clientes/3", new { id = 3, companyName = "Ferretería Norte" });
        _factory.Api.OnJson("GET", "/api/current-accounts/3", new
        {
            customerId = 3, customerName = "Ferretería Norte", billingBalance = 5000.5m, budgetBalance = 0m, totalBalance = 5000.5m
        });
        _factory.Api.OnJson("GET", "/api/payments/allocatable-documents", new[]
        {
            new
            {
                documentKind = "Invoice", documentId = 7, branchId = 1, customerId = 3, description = "Factura A 0002-00000015",
                date = new DateTime(2026, 3, 5), total = 2420m, linkedCreditNotes = 0m, allocated = 0m, outstanding = 2420m,
                status = "Pending", isVoided = false
            },
            new
            {
                documentKind = "Invoice", documentId = 8, branchId = 1, customerId = 3, description = "Factura A 0002-00000001",
                date = new DateTime(2025, 1, 2), total = 900m, linkedCreditNotes = 0m, allocated = 0m, outstanding = 900m,
                status = "Unknown", isVoided = false
            }
        });
    }

    private void StubPaymentDetail()
    {
        _factory.Api.OnJson("GET", "/api/payments/55", new
        {
            id = 12, branchId = 1, branchName = "Central", paymentNumber = 55, paymentDate = new DateTime(2026, 3, 5),
            customerId = 3, customerName = "Ferretería Norte", customerCUIT = "30-12345678-9", totalAmount = 1234.56m,
            appliesTo = "Billing", isVoided = false, allocatedAmount = 1000m, unallocatedAmount = 234.56m,
            details = new[]
            {
                new { id = 1, lineNumber = 1, paymentMethodId = 1, paymentMethodCode = "EF", paymentMethodDescription = "Efectivo", amount = 1234.56m, notes = (string?)null }
            },
            allocations = new[]
            {
                new
                {
                    id = 1, documentKind = "Invoice", documentId = 7, documentDescription = "Factura A 0002-00000015", amount = 1000m,
                    allocatedAt = new DateTime(2026, 3, 6), isReversed = false, reversedAt = (DateTime?)null, reversalReason = (string?)null
                },
                new
                {
                    id = 2, documentKind = "Invoice", documentId = 8, documentDescription = "Factura A 0002-00000001", amount = 50m,
                    allocatedAt = new DateTime(2026, 3, 6), isReversed = true, reversedAt = (DateTime?)new DateTime(2026, 3, 7, 14, 30, 0), reversalReason = "Error de carga"
                }
            }
        });
    }

    private void StubStock()
    {
        _factory.Api.OnJson("GET", "/api/stock/resumen", new[]
        {
            new
            {
                productId = 1, productCode = "P-1", productDescription = "Tornillo", categoryName = "Ferretería", stockTotal = 1234m,
                minimumStock = 10, bajoMinimo = false, salePrice = 1234.56m, valorStock = 1523000.5m
            },
            new
            {
                productId = 2, productCode = "P-2", productDescription = "Tuerca", categoryName = (string?)null, stockTotal = 2m,
                minimumStock = 10, bajoMinimo = true, salePrice = 10m, valorStock = 20m
            }
        });
    }

    private void StubUsers()
    {
        _factory.Api.OnJson("GET", "/api/users", new[]
        {
            new
            {
                id = "u-2", userName = "carla", displayName = "Carla Gómez", roles = new[] { "Consulta" }, isActive = true,
                twoFactorEnabled = true, mustChangePassword = true, lockedOutUntilUtc = (DateTime?)new DateTime(2026, 3, 5, 12, 0, 0, DateTimeKind.Utc),
                salesRepId = (int?)null, createdAtUtc = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc)
            },
            new
            {
                id = "u-3", userName = "beto", displayName = "Beto Ruiz", roles = new[] { "Consulta" }, isActive = false,
                twoFactorEnabled = false, mustChangePassword = false, lockedOutUntilUtc = (DateTime?)null,
                salesRepId = (int?)null, createdAtUtc = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc)
            }
        });
        _factory.Api.OnJson("GET", "/api/vendedores", new[] { new { id = 1, firstName = "Luis", name = "Luis Gómez" } });
    }

    private void StubDebitNoteWithBalance(string status)
    {
        object[] lines =
        [
            new { itemNumber = 1, productCode = "P-1", productDescription = "Tornillo", quantity = 2m, unitPrice = 1000m, subtotal = 2000m }
        ];
        _factory.Api.OnJson("GET", "/api/notas-debito/number/8101", new
        {
            id = 6, voucherType = "B", pointOfSale = 3, debitNoteNumber = 8101, debitNoteDate = new DateTime(2026, 3, 5),
            customerName = "Ferretería Norte", customerCUIT = "30-12345678-9", subtotal = 2000m, vatAmount = 420m,
            iibbAmount = 0m, discountAmount = 0m, total = 2420m, isVoided = false, details = lines
        });
        _factory.Api.OnJson("GET", "/api/receivables/DebitNote/6", new
        {
            documentKind = "DebitNote", documentId = 6, branchId = 1, customerId = 3, description = "ND B 0003-00008101",
            date = new DateTime(2026, 3, 5), total = 2420m, linkedCreditNotes = 0m, allocated = 1185.44m, outstanding = 1234.56m,
            status, isVoided = false
        });
    }

    // ---- Shared components (defect D1) ----

    [Theory]
    [InlineData("Pending", "Pendiente")]
    [InlineData("Partial", "Parcial")]
    [InlineData("Paid", "Pagado")]
    [InlineData("Unknown", "Sin determinar")]
    public async Task BalanceBlock_InSpanish_ShowsSpanishLabelsAndArgentineAmount(string status, string label)
    {
        StubDebitNoteWithBalance(status);
        using var browser = await SignedInBrowserAsync("es-AR");

        var html = await GetHtmlAsync(browser, "/debit-notes/B/3/8101");

        html.Should().Contain("Saldo pendiente:").And.Contain("1.234,56").And.Contain($">{label}</span>");
    }

    [Theory]
    [InlineData("Pending", "Pending")]
    [InlineData("Partial", "Partial")]
    [InlineData("Paid", "Paid")]
    [InlineData("Unknown", "Undetermined")]
    public async Task BalanceBlock_InEnglish_ShowsEnglishLabelsAndUsAmount(string status, string label)
    {
        StubDebitNoteWithBalance(status);
        using var browser = await SignedInBrowserAsync("en-US");

        var html = await GetHtmlAsync(browser, "/debit-notes/B/3/8101");

        html.Should().Contain("Outstanding balance:").And.Contain("1,234.56").And.Contain($">{label}</span>")
            .And.NotContain("Saldo pendiente").And.NotContain("Sin determinar").And.NotContain("Pendiente")
            .And.NotContain("Parcial").And.NotContain("Pagado");
    }

    // ---- Payments ----

    [Fact]
    public async Task PaymentList_InSpanish_ShowsSpanishTextsAndArgentineFormats()
    {
        StubPaymentsList();
        using var browser = await SignedInBrowserAsync("es-AR");

        var html = await GetHtmlAsync(browser, PaymentsListUrl);

        html.Should().Contain("<title>Pagos - SPC</title>").And.Contain(">Pagos registrados</h3>").And.Contain(">Nuevo pago</a>")
            .And.Contain(">Desde</label>").And.Contain(">Hasta</label>").And.Contain(">Estado</label>").And.Contain(">Vigentes</option>")
            .And.Contain(">Anulados</option>").And.Contain(">Cliente</label>").And.Contain(">Sucursal</label>").And.Contain(">Línea</label>")
            .And.Contain(">N.º de recibo</label>").And.Contain(">Buscar</button>").And.Contain(">Limpiar</button>")
            .And.Contain(">L1 / Facturación</option>").And.Contain(">L2 / Presupuestos</option>")
            .And.Contain(">Recibo</th>").And.Contain(">Vigente</td>").And.Contain(">Ver / imprimir</a>")
            .And.Contain(">5/3/2026</td>").And.Contain("1.234,56").And.Contain("Ferretería Norte")
            .And.Contain("1 pagos").And.Contain(">Anterior</button>").And.Contain("Página 1").And.Contain(">Siguiente</button>");
    }

    [Fact]
    public async Task PaymentList_InEnglish_ShowsEnglishTextsAndUsFormats()
    {
        StubPaymentsList();
        using var browser = await SignedInBrowserAsync("en-US");

        var html = await GetHtmlAsync(browser, PaymentsListUrl);

        html.Should().Contain("<title>Payments - SPC</title>").And.Contain(">Registered payments</h3>").And.Contain(">New payment</a>")
            .And.Contain(">From</label>").And.Contain(">To</label>").And.Contain(">Status</label>").And.Contain(">Active</option>")
            .And.Contain(">Voided</option>").And.Contain(">Customer</label>").And.Contain(">Branch</label>").And.Contain(">Line</label>")
            .And.Contain(">Receipt no.</label>").And.Contain(">Search</button>").And.Contain(">Clear</button>")
            .And.Contain(">L1 / Billing</option>").And.Contain(">L2 / Quotes</option>")
            .And.Contain(">Receipt</th>").And.Contain(">Active</td>").And.Contain(">View / print</a>")
            .And.Contain(">3/5/2026</td>").And.Contain("1,234.56").And.Contain("Ferretería Norte")
            .And.Contain("1 payments").And.Contain(">Previous</button>").And.Contain("Page 1").And.Contain(">Next</button>")
            .And.NotContain("Pagos registrados").And.NotContain("Desde").And.NotContain("Vigente").And.NotContain("Ver / imprimir")
            .And.NotContain("Anterior");
    }

    [Fact]
    public async Task NewPayment_InSpanish_ShowsSpanishTextsAndAllocationPicker()
    {
        StubNewPayment();
        using var browser = await SignedInBrowserAsync("es-AR");

        var html = await GetHtmlAsync(browser, "/payments/new?customerId=3&branchId=1&appliesTo=Billing&amount=1000");

        html.Should().Contain("<title>Nuevo pago - SPC</title>").And.Contain(">Nuevo pago de cliente</h3>").And.Contain(">Cliente</label>")
            .And.Contain(">Sucursal</label>").And.Contain(">Fecha</label>").And.Contain(">Línea seleccionada</label>")
            .And.Contain(">L1 / Facturación</option>").And.Contain("placeholder=\"Buscar por código o nombre...\"")
            .And.Contain(">Actualizar saldos</button>").And.Contain("Saldos actuales:").And.Contain("5.000,50").And.Contain("Total a pagar:")
            .And.Contain("Saldo resultante (L1):").And.Contain(">Formas de pago</h5>").And.Contain(">Agregar método</button>")
            .And.Contain(">Observaciones</label>").And.Contain(">Guardar pago</button>")
            .And.Contain("Imputar a comprobantes").And.Contain("Incluir comprobantes históricos (sin determinar)")
            .And.Contain(">Comprobante</th>").And.Contain(">Saldo pendiente</th>").And.Contain(">Importe a imputar</th>")
            .And.Contain(">Pendiente</span>").And.Contain(">Sin determinar</span>").And.Contain(">5/3/2026</td>").And.Contain("2.420,00")
            .And.Contain("Total imputado:").And.Contain("Saldo a cuenta:").And.Contain("Seleccionar Factura A 0002-00000015");
    }

    [Fact]
    public async Task NewPayment_InEnglish_ShowsEnglishTextsAndAllocationPicker()
    {
        StubNewPayment();
        using var browser = await SignedInBrowserAsync("en-US");

        var html = await GetHtmlAsync(browser, "/payments/new?customerId=3&branchId=1&appliesTo=Billing&amount=1000");

        html.Should().Contain("<title>New payment - SPC</title>").And.Contain(">New customer payment</h3>").And.Contain(">Customer</label>")
            .And.Contain(">Branch</label>").And.Contain(">Date</label>").And.Contain(">Selected line</label>")
            .And.Contain(">L1 / Billing</option>").And.Contain("placeholder=\"Search by code or name...\"")
            .And.Contain(">Refresh balances</button>").And.Contain("Current balances:").And.Contain("$5,000.50").And.Contain("Total to pay:")
            .And.Contain("Resulting balance (L1):").And.Contain(">Payment methods</h5>").And.Contain(">Add method</button>")
            .And.Contain(">Notes</label>").And.Contain(">Save payment</button>")
            .And.Contain("Allocate to documents").And.Contain("Include historical documents (undetermined)")
            .And.Contain(">Document</th>").And.Contain(">Outstanding balance</th>").And.Contain(">Amount to allocate</th>")
            .And.Contain(">Pending</span>").And.Contain(">Undetermined</span>").And.Contain(">3/5/2026</td>").And.Contain("$2,420.00")
            .And.Contain("Total allocated:").And.Contain("Balance on account:").And.Contain("Select Factura A 0002-00000015")
            .And.NotContain("Saldo pendiente").And.NotContain("Sin determinar").And.NotContain("Pendiente").And.NotContain("Imputar")
            .And.NotContain("Guardar").And.NotContain("Seleccione").And.NotContain("Observaciones");
    }

    [Fact]
    public async Task PaymentDetail_InSpanish_ShowsSpanishTextsAndArgentineFormats()
    {
        StubPaymentDetail();
        using var browser = await SignedInBrowserAsync("es-AR");

        var html = await GetHtmlAsync(browser, "/payments/55?branchId=1&customerId=3");

        html.Should().Contain("<title>Detalle de pago - SPC</title>").And.Contain(">Pago 55</h3>").And.Contain("Formato del recibo")
            .And.Contain(">Oficial</option>").And.Contain(">Imprimir recibo</a>").And.Contain(">Descargar PDF</a>")
            .And.Contain(">Anular pago</button>").And.Contain(">Volver</button>").And.Contain("Cliente:").And.Contain("Sucursal:")
            .And.Contain("Fecha:").And.Contain("5/3/2026").And.Contain("1.234,56").And.Contain("Línea:").And.Contain("L1 / Facturación")
            .And.Contain("Importe en letras:").And.Contain(">Formas de pago</strong>").And.Contain(">Código</th>").And.Contain(">Descripción</th>")
            .And.Contain(">Importe</th>").And.Contain(">Notas</th>").And.Contain(">Imputaciones</strong>")
            .And.Contain(">Imputar saldo a cuenta</button>").And.Contain(">Comprobante</th>").And.Contain(">Estado</th>")
            .And.Contain(">Revertida</span>").And.Contain(">Activa</span>").And.Contain(">Revertir</button>")
            .And.Contain("6/3/2026").And.Contain("7/3/2026").And.Contain("14:30").And.Contain("Error de carga")
            .And.Contain("Imputado:").And.Contain("Saldo a cuenta:").And.Contain("234,56");
    }

    [Fact]
    public async Task PaymentDetail_InEnglish_ShowsEnglishTextsAndUsFormats()
    {
        StubPaymentDetail();
        using var browser = await SignedInBrowserAsync("en-US");

        var html = await GetHtmlAsync(browser, "/payments/55?branchId=1&customerId=3");

        html.Should().Contain("<title>Payment detail - SPC</title>").And.Contain(">Payment 55</h3>").And.Contain("Receipt format")
            .And.Contain(">Official</option>").And.Contain(">Print receipt</a>").And.Contain(">Download PDF</a>")
            .And.Contain(">Void payment</button>").And.Contain(">Back</button>").And.Contain("Customer:").And.Contain("Branch:")
            .And.Contain("Date:").And.Contain("3/5/2026").And.Contain("1,234.56").And.Contain("Line:").And.Contain("L1 / Billing")
            .And.Contain(">Payment methods</strong>").And.Contain(">Code</th>").And.Contain(">Description</th>")
            .And.Contain(">Amount</th>").And.Contain(">Notes</th>").And.Contain(">Allocations</strong>")
            .And.Contain(">Allocate balance on account</button>").And.Contain(">Document</th>").And.Contain(">Status</th>")
            .And.Contain(">Reversed</span>").And.Contain(">Active</span>").And.Contain(">Reverse</button>")
            .And.Contain("3/6/2026").And.Contain("3/7/2026").And.Contain("2:30").And.Contain("Error de carga")
            .And.Contain("Allocated:").And.Contain("Balance on account:").And.Contain("$234.56")
            .And.NotContain("Importe en letras").And.NotContain("Imputaciones").And.NotContain("Anular").And.NotContain("Volver")
            .And.NotContain("Cliente:").And.NotContain("Linea").And.NotContain("Oficial").And.NotContain("IsVoided");
    }

    [Fact]
    public async Task PaymentDetail_Voided_ShowsTheVoidedBadgeInTheLanguageOfTheUser()
    {
        _factory.Api.OnJson("GET", "/api/payments/56", new
        {
            id = 13, branchId = 1, branchName = "Central", paymentNumber = 56, paymentDate = new DateTime(2026, 3, 5),
            customerId = 3, customerName = "Ferretería Norte", totalAmount = 100m, appliesTo = "Budget", isVoided = true,
            allocatedAmount = 0m, unallocatedAmount = 100m, details = Array.Empty<object>(), allocations = Array.Empty<object>()
        });
        using var english = await SignedInBrowserAsync("en-US");
        var englishHtml = await GetHtmlAsync(english, "/payments/56?branchId=1&customerId=3");
        using var spanish = await SignedInBrowserAsync("es-AR");
        var spanishHtml = await GetHtmlAsync(spanish, "/payments/56?branchId=1&customerId=3");

        englishHtml.Should().Contain(">Voided</span>").And.Contain("The payment has no allocations.").And.Contain("L2 / Quotes")
            .And.NotContain("IsVoided").And.NotContain("Anulado");
        spanishHtml.Should().Contain(">Anulado</span>").And.Contain("El pago no tiene imputaciones.").And.Contain("L2 / Presupuestos")
            .And.NotContain("IsVoided").And.NotContain("Voided");
    }

    [Theory]
    [InlineData("en-US", "Layaway", "Layaway")]
    [InlineData("en-US", "", "—")]
    [InlineData("es-AR", "Layaway", "Layaway")]
    public async Task PaymentLine_WhenUnknownOrEmpty_IsLabelledTheSameOnTheListAndTheDetail(string language, string appliesTo, string label)
    {
        _factory.Api.OnJson("GET", "/api/payments/search", new
        {
            dateFrom = new DateTime(2026, 3, 1), dateTo = new DateTime(2026, 3, 31), totalCount = 1, page = 1, pageSize = 25,
            items = new[]
            {
                new
                {
                    id = 14, branchId = 1, branchName = "Central", paymentNumber = 57, paymentDate = new DateTime(2026, 3, 5),
                    customerId = 3, customerName = "Ferretería Norte", totalAmount = 100m, appliesTo, isVoided = false
                }
            }
        });
        _factory.Api.OnJson("GET", "/api/clientes/all", new[] { new { id = 3, companyName = "Ferretería Norte" } });
        _factory.Api.OnJson("GET", "/api/sucursales", new[] { new { id = 1, code = "CEN", name = "Central", pointOfSale = 2 } });
        _factory.Api.OnJson("GET", "/api/payments/57", new
        {
            id = 14, branchId = 1, branchName = "Central", paymentNumber = 57, paymentDate = new DateTime(2026, 3, 5),
            customerId = 3, customerName = "Ferretería Norte", totalAmount = 100m, appliesTo, isVoided = false,
            allocatedAmount = 0m, unallocatedAmount = 100m, details = Array.Empty<object>(), allocations = Array.Empty<object>()
        });
        using var browser = await SignedInBrowserAsync(language);

        var list = await GetHtmlAsync(browser, PaymentsListUrl);
        var detail = await GetHtmlAsync(browser, "/payments/57?branchId=1&customerId=3");

        list.Should().Contain($"<td>{label}</td>").And.NotContain("<td>L1 / ").And.NotContain("<td>L2 / ");
        detail.Should().MatchRegex($@"</strong>\s*{label}\s*</p>");
        detail.Should().NotContain("L1 / Billing").And.NotContain("L1 / Facturación");
    }

    // ---- Current account ----

    [Fact]
    public async Task CurrentAccount_InSpanish_ShowsSpanishTexts()
    {
        using var browser = await SignedInBrowserAsync("es-AR");

        var html = await GetHtmlAsync(browser, "/cuenta-corriente");

        html.Should().Contain("<title>Cuenta corriente - SPC</title>").And.Contain(">Cuenta corriente</h3>")
            .And.Contain(">Seleccionar cliente</label>").And.Contain("placeholder=\"Buscar por código o razón social...\"")
            .And.Contain("Seleccione un cliente para ver su cuenta corriente.");
    }

    [Fact]
    public async Task CurrentAccount_InEnglish_ShowsEnglishTexts()
    {
        using var browser = await SignedInBrowserAsync("en-US");

        var html = await GetHtmlAsync(browser, "/cuenta-corriente");

        html.Should().Contain("<title>Current account - SPC</title>").And.Contain(">Current account</h3>")
            .And.Contain(">Select customer</label>").And.Contain("placeholder=\"Search by code or company name...\"")
            .And.Contain("Select a customer to see their current account.")
            .And.NotContain("Seleccion").And.NotContain("Cuenta Corriente");
    }

    // ---- Stock ----

    [Fact]
    public async Task Stock_InSpanish_ShowsSpanishTextsAndArgentineFormats()
    {
        StubStock();
        using var browser = await SignedInBrowserAsync("es-AR");

        var html = await GetHtmlAsync(browser, "/stock");

        html.Should().Contain("<title>Stock - SPC</title>").And.Contain(">Consulta de stock</h3>").And.Contain("Solo bajo mínimo")
            .And.Contain("placeholder=\"Buscar por código o descripción...\"").And.Contain(">Buscar</button>")
            .And.Contain("2 producto(s)").And.Contain("Valor total:").And.Contain(">Código</th>").And.Contain(">Descripción</th>")
            .And.Contain(">Categoría</th>").And.Contain(">Mínimo</th>").And.Contain(">Precio</th>").And.Contain(">Valor</th>")
            .And.Contain(">Estado</th>").And.Contain(">Bajo mínimo</span>").And.Contain(">OK</span>").And.Contain("TOTALES")
            .And.Contain("1.234,56").And.Contain("1.234").And.Contain("1.523.020,50");
    }

    [Fact]
    public async Task Stock_InEnglish_ShowsEnglishTextsAndUsFormats()
    {
        StubStock();
        using var browser = await SignedInBrowserAsync("en-US");

        var html = await GetHtmlAsync(browser, "/stock");

        html.Should().Contain("<title>Stock - SPC</title>").And.Contain(">Stock inquiry</h3>").And.Contain("Below minimum only")
            .And.Contain("placeholder=\"Search by code or description...\"").And.Contain(">Search</button>")
            .And.Contain("2 product(s)").And.Contain("Total value:").And.Contain(">Code</th>").And.Contain(">Description</th>")
            .And.Contain(">Category</th>").And.Contain(">Minimum</th>").And.Contain(">Price</th>").And.Contain(">Value</th>")
            .And.Contain(">Status</th>").And.Contain(">Below minimum</span>").And.Contain(">OK</span>").And.Contain("TOTALS")
            .And.Contain("$1,234.56").And.Contain("1,234").And.Contain("$1,523,020.50")
            .And.NotContain("Consulta").And.NotContain("Buscar").And.NotContain("Mínimo").And.NotContain("TOTALES");
    }

    // ---- Users ----

    [Fact]
    public async Task Users_InSpanish_ShowsSpanishTextsAndArgentineDate()
    {
        StubUsers();
        using var browser = await SignedInBrowserAsync("es-AR");

        var html = await GetHtmlAsync(browser, "/users");

        html.Should().Contain("<title>Usuarios - SPC</title>").And.Contain(">Usuarios</h3>").And.Contain(">Nuevo usuario</button>")
            .And.Contain(">Usuario</th>").And.Contain(">Nombre</th>").And.Contain(">Rol</th>").And.Contain(">Estado</th>")
            .And.Contain(">Bloqueado</th>").And.Contain(">Vendedor</th>").And.Contain(">Acciones</th>")
            .And.Contain(">Activo</span>").And.Contain(">Inactivo</span>").And.Contain("Debe cambiar contraseña")
            .And.Contain(">Sí</td>").And.Contain("Hasta 5/3/2026").And.Contain(">Editar</button>").And.Contain(">Desactivar</button>")
            .And.Contain(">Activar</button>").And.Contain(">Restablecer contraseña</button>").And.Contain(">Restablecer 2FA</button>")
            .And.Contain(">Desbloquear</button>").And.Contain("carla").And.Contain("Carla Gómez");
    }

    [Fact]
    public async Task Users_InEnglish_ShowsEnglishTextsAndUsDate()
    {
        StubUsers();
        using var browser = await SignedInBrowserAsync("en-US");

        var html = await GetHtmlAsync(browser, "/users");

        html.Should().Contain("<title>Users - SPC</title>").And.Contain(">Users</h3>").And.Contain(">New user</button>")
            .And.Contain(">User</th>").And.Contain(">Name</th>").And.Contain(">Role</th>").And.Contain(">Status</th>")
            .And.Contain(">Locked</th>").And.Contain(">Salesperson</th>").And.Contain(">Actions</th>")
            .And.Contain(">Active</span>").And.Contain(">Inactive</span>").And.Contain("Must change password")
            .And.Contain(">Yes</td>").And.Contain("Until 3/5/2026").And.Contain(">Edit</button>").And.Contain(">Deactivate</button>")
            .And.Contain(">Activate</button>").And.Contain(">Reset password</button>").And.Contain(">Reset 2FA</button>")
            .And.Contain(">Unlock</button>").And.Contain("carla").And.Contain("Carla Gómez")
            .And.NotContain("Nuevo usuario").And.NotContain("Desactivar").And.NotContain("Hasta").And.NotContain(">Sí<")
            .And.NotContain("Debe cambiar");
    }
}
