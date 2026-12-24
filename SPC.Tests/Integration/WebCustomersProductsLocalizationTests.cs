using System.Net;
using FluentAssertions;
using SPC.Tests.Infrastructure;

namespace SPC.Tests.Integration;

/// <summary>
/// Customers and products screens in Spanish and English (i18n S1, S4, S6): list, create and edit pages, the
/// mixed-language leftovers ("Customers", "Nuevo Customer", "Code", "City", "Phone"...) and culture formats.
/// </summary>
public sealed class WebCustomersProductsLocalizationTests : IDisposable
{
    private readonly SpcWebFrontendFactory _factory = new();
    private readonly List<IDisposable> _disposables = [];

    public void Dispose()
    {
        _disposables.ForEach(disposable => disposable.Dispose());
        _factory.Dispose();
    }

    private async Task<HttpClient> SignedInBrowserAsync(string role = "Admin")
    {
        var api = _factory.Api;
        api.OnJson("POST", "/api/auth/login", StubApiHandler.Tokens(role));
        api.OnJson("GET", "/api/auth/me", new
        {
            id = "user-1", userName = "ana", displayName = "Ana Pérez", roles = new[] { role },
            mustChangePassword = false, twoFactorEnabled = false
        });
        api.OnJson("GET", "/api/clientes/count", new { total = 1 });
        api.OnJson("GET", "/api/clientes", new[] { Customer() });
        api.OnJson("GET", "/api/clientes/5", Customer());
        api.OnJson("GET", "/api/TaxConditions", new[] { new { id = 1, description = "Responsable Inscripto", invoiceType = "A" } });
        api.OnJson("GET", "/api/vendedores", Array.Empty<object>());
        api.OnJson("GET", "/api/zonasventas", Array.Empty<object>());
        api.OnJson("GET", "/api/productos", new[] { Product() });
        api.OnJson("GET", "/api/productos/7", Product());
        api.OnJson("GET", "/api/rubros", new[] { new { id = 1, name = "Herramientas" } });
        api.OnJson("GET", "/api/UnitsOfMeasure", new[] { new { id = 1, code = "UN", name = "Unidad" } });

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

    private static object Customer() => new
    {
        id = 5, companyName = "Ferretería Norte", tradeName = "Norte", cuit = "30-11111111-1", city = "Rosario",
        phone = "341-555-0101", taxConditionDescription = "Responsable Inscripto", isActive = true
    };

    private static object Product() => new
    {
        id = 7, code = "TOR-01", description = "Tornillo", supplierCode = "P-9", salePrice = 1234.5m,
        vatPercent = 21m, categoryName = "Herramientas", isActive = true
    };

    private static async Task<string> GetHtmlAsync(HttpClient browser, string path, string language)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.TryAddWithoutValidation("Accept-Language", language);
        using var response = await browser.SendAsync(request);
        response.StatusCode.Should().Be(HttpStatusCode.OK, path);
        return WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
    }

    // ---- Customers ----

    [Fact]
    public async Task CustomersList_InSpanish_UsesSpanishTextsOnly()
    {
        var browser = await SignedInBrowserAsync();

        var html = await GetHtmlAsync(browser, "/clientes", "es-AR");

        html.Should().Contain("<title>Clientes - SPC</title>").And.Contain(">Clientes</h3>")
            .And.Contain("Nuevo cliente").And.Contain(">Código</th>").And.Contain(">Razón social</th>")
            .And.Contain(">Ciudad</th>").And.Contain(">Teléfono</th>").And.Contain(">Cond. IVA</th>")
            .And.Contain(">Acciones</th>").And.Contain("Buscar por nombre o razón social...")
            .And.Contain("Mostrando 1 de 1 clientes")
            .And.NotContain("Customers").And.NotContain("Nuevo Customer").And.NotContain(">Code</th>")
            .And.NotContain(">City</th>").And.NotContain(">Phone</th>").And.NotContain("Razon Social");
    }

    [Fact]
    public async Task CustomersList_InEnglish_UsesEnglishTextsOnly()
    {
        var browser = await SignedInBrowserAsync();

        var html = await GetHtmlAsync(browser, "/clientes", "en-US");

        html.Should().Contain("<title>Customers - SPC</title>").And.Contain(">Customers</h3>")
            .And.Contain("New customer").And.Contain(">Code</th>").And.Contain(">Company name</th>")
            .And.Contain(">City</th>").And.Contain(">Phone</th>").And.Contain(">Actions</th>")
            .And.Contain("Search by name or company name...").And.Contain("Showing 1 of 1 customers")
            .And.Contain(">Edit").And.Contain(">Delete")
            .And.NotContain("Razón social").And.NotContain(">Ciudad</th>").And.NotContain(">Teléfono</th>")
            .And.NotContain(">Acciones</th>").And.NotContain("Mostrando").And.NotContain("Buscar");
    }

    [Theory]
    [InlineData("/clientes/nuevo", "es-AR", "<title>Nuevo cliente - SPC</title>", "Razón social *", "Nombre de fantasía", "Ciudad", "Celular", "Vendedor", "Notas")]
    [InlineData("/clientes/nuevo", "en-US", "<title>New customer - SPC</title>", "Company name *", "Trade name", "City", "Mobile", "Sales rep", "Notes")]
    [InlineData("/clientes/editar/5", "es-AR", "<title>Editar cliente - SPC</title>", "Razón social *", "Nombre de fantasía", "Ciudad", "Celular", "Vendedor", "Notas")]
    [InlineData("/clientes/editar/5", "en-US", "<title>Edit customer - SPC</title>", "Company name *", "Trade name", "City", "Mobile", "Sales rep", "Notes")]
    public async Task CustomerForms_ShowTextsInTheRequestLanguage(
        string path, string language, string title, string companyName, string tradeName, string city, string mobile,
        string salesRep, string notes)
    {
        var browser = await SignedInBrowserAsync();

        var html = await GetHtmlAsync(browser, path, language);

        html.Should().Contain(title).And.Contain(companyName).And.Contain(tradeName).And.Contain(">" + city + "</label>")
            .And.Contain(">" + mobile + "</label>").And.Contain(">" + salesRep + "</label>")
            .And.Contain(">" + notes + "</h5>")
            .And.NotContain("Nuevo Customer").And.NotContain("Name Fantasía").And.NotContain(">SalesRep<");
        if (language == "es-AR")
        {
            html.Should().Contain("Guardar").And.NotContain("Customers").And.NotContain(">Mobile</label>");
        }
        else
        {
            html.Should().Contain("Save").And.NotContain("Guardar").And.NotContain("Razón").And.NotContain("Cancelar");
        }
    }

    [Theory]
    [InlineData("es-AR", "Cliente no encontrado")]
    [InlineData("en-US", "Customer not found")]
    public async Task CustomerEdit_WhenMissing_ShowsNotFoundInTheRequestLanguage(string language, string expected)
    {
        var browser = await SignedInBrowserAsync();

        var html = await GetHtmlAsync(browser, "/clientes/editar/99", language);

        html.Should().Contain(expected);
    }

    [Theory]
    [InlineData("/clientes/nuevo", "es-AR", "Ruta de navegación")]
    [InlineData("/clientes/nuevo", "en-US", "Breadcrumb")]
    [InlineData("/clientes/editar/5", "es-AR", "Ruta de navegación")]
    [InlineData("/clientes/editar/5", "en-US", "Breadcrumb")]
    [InlineData("/productos/nuevo", "es-AR", "Ruta de navegación")]
    [InlineData("/productos/nuevo", "en-US", "Breadcrumb")]
    [InlineData("/productos/editar/7", "es-AR", "Ruta de navegación")]
    [InlineData("/productos/editar/7", "en-US", "Breadcrumb")]
    public async Task Forms_LabelTheBreadcrumbNavigationInTheRequestLanguage(string path, string language, string label)
    {
        var browser = await SignedInBrowserAsync();

        var html = await GetHtmlAsync(browser, path, language);

        html.Should().Contain($"<nav aria-label=\"{label}\">").And.NotContain("aria-label=\"breadcrumb\"");
    }

    // ---- Products ----

    [Fact]
    public async Task ProductsList_InSpanish_UsesSpanishTextsAndArgentineAmounts()
    {
        var browser = await SignedInBrowserAsync();

        var html = await GetHtmlAsync(browser, "/productos", "es-AR");

        html.Should().Contain("<title>Productos - SPC</title>").And.Contain(">Productos</h4>")
            .And.Contain("Nuevo producto").And.Contain(">Categoría</th>").And.Contain(">Precio de venta</th>")
            .And.Contain("1 producto(s) encontrado(s)").And.Contain("Prov.: P-9").And.Contain("1.234,50")
            .And.NotContain("Products").And.NotContain("Nuevo Product").And.NotContain(">Category</th>");
    }

    [Fact]
    public async Task ProductsList_InEnglish_UsesEnglishTextsAndUsAmounts()
    {
        var browser = await SignedInBrowserAsync();

        var html = await GetHtmlAsync(browser, "/productos", "en-US");

        html.Should().Contain("<title>Products - SPC</title>").And.Contain(">Products</h4>")
            .And.Contain("New product").And.Contain(">Category</th>").And.Contain(">Sale price</th>")
            .And.Contain(">Description</th>").And.Contain("1 product(s) found").And.Contain("Supp.: P-9")
            .And.Contain("1,234.50")
            .And.NotContain("1.234,50").And.NotContain("Descripción").And.NotContain("Precio").And.NotContain("Acciones");
    }

    [Theory]
    [InlineData("/productos/nuevo", "es-AR", "<title>Nuevo producto - SPC</title>", "Datos del producto", "Código proveedor", "Unidad de medida", "Stock mínimo", "Categoría")]
    [InlineData("/productos/nuevo", "en-US", "<title>New product - SPC</title>", "Product details", "Supplier code", "Unit of measure", "Minimum stock", "Category")]
    [InlineData("/productos/editar/7", "es-AR", "<title>Editar producto - SPC</title>", "Datos del producto", "Código proveedor", "Unidad de medida", "Stock mínimo", "Categoría")]
    [InlineData("/productos/editar/7", "en-US", "<title>Edit product - SPC</title>", "Product details", "Supplier code", "Unit of measure", "Minimum stock", "Category")]
    public async Task ProductForms_ShowTextsInTheRequestLanguage(
        string path, string language, string title, string details, string supplierCode, string unit, string minimumStock,
        string category)
    {
        var browser = await SignedInBrowserAsync();

        var html = await GetHtmlAsync(browser, path, language);

        html.Should().Contain(title).And.Contain(">" + details + "</h5>").And.Contain(">" + supplierCode + "</label>")
            .And.Contain(">" + unit + "</label>").And.Contain(">" + minimumStock + "</label>")
            .And.Contain(">" + category + "</label>")
            .And.NotContain("Nuevo Product").And.NotContain("Datos del Product");
        if (language == "en-US")
        {
            html.Should().Contain("Save").And.NotContain("Guardar").And.NotContain("Código").And.NotContain("Cancelar");
        }
        else
        {
            html.Should().Contain("Guardar").And.NotContain(">Category</label>").And.NotContain("Products");
        }
    }

    [Theory]
    [InlineData("es-AR", "Producto no encontrado")]
    [InlineData("en-US", "Product not found")]
    public async Task ProductEdit_WhenMissing_ShowsNotFoundInTheRequestLanguage(string language, string expected)
    {
        var browser = await SignedInBrowserAsync();

        var html = await GetHtmlAsync(browser, "/productos/editar/99", language);

        html.Should().Contain(expected);
    }
}
