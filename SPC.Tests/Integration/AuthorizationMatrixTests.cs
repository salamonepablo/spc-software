using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SPC.API.Contracts.Customers;
using SPC.API.Data;
using SPC.API.Data.Identity;
using SPC.API.Services.Security;
using SPC.Shared.Security;
using SPC.Tests.Infrastructure;

namespace SPC.Tests.Integration;

/// <summary>
/// Authorization of every API endpoint group through HTTP (S4): fallback policy, read/write roles,
/// must_change_password, 401 vs 403 and no data change on rejected writes.
/// Uses the test authentication scheme (headers) of <see cref="SPCWebApplicationFactory"/>.
/// </summary>
public class AuthorizationMatrixTests : IClassFixture<SPCWebApplicationFactory>
{
    private readonly SPCWebApplicationFactory _factory;
    private readonly HttpClient _client;

    public AuthorizationMatrixTests(SPCWebApplicationFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    /// <summary>Representative GET of every endpoint group, including legacy Spanish groups and PDFs.</summary>
    public static TheoryData<string> ReadProbes => new()
    {
        "/",
        "/api/license",
        "/api/payments/search",
        "/api/pagos/search",
        "/api/payments/999999/receipt/pdf",
        "/api/pagos/999999/receipt/pdf/download",
        "/api/invoices",
        "/api/facturas",
        "/api/quotes",
        "/api/presupuestos",
        "/api/notas-credito",
        "/api/notas-debito",
        "/api/delivery-notes",
        "/api/delivery-notes/999999/pdf",
        "/api/clientes/all",
        "/api/productos",
        "/api/stock",
        "/api/current-accounts/1",
        "/api/receivables/invoice/999999",
        "/api/vendedores",
        "/api/TaxConditions",
        "/api/payment-methods",
        "/api/documenttypes"
    };

    /// <summary>
    /// Representative write of every endpoint group with writes. Targets missing records or incomplete bodies so a
    /// request that passes authorization fails fast in the handler without changing data.
    /// </summary>
    public static TheoryData<string, string> WriteProbes => new()
    {
        { "POST", "/api/payments" },
        { "POST", "/api/payments/999999/anular" },
        { "POST", "/api/payments/999999/allocations" },
        { "POST", "/api/payments/999999/allocations/1/reverse" },
        { "POST", "/api/pagos" },
        { "POST", "/api/pagos/999999/anular" },
        { "POST", "/api/invoices" },
        { "POST", "/api/invoices/999999/anular" },
        { "POST", "/api/facturas" },
        { "POST", "/api/facturas/999999/anular" },
        { "POST", "/api/quotes" },
        { "POST", "/api/quotes/999999/anular" },
        { "POST", "/api/presupuestos" },
        { "POST", "/api/presupuestos/999999/anular" },
        { "POST", "/api/notas-credito" },
        { "POST", "/api/notas-credito/999999/anular" },
        { "POST", "/api/notas-debito" },
        { "POST", "/api/notas-debito/999999/anular" },
        { "POST", "/api/delivery-notes" },
        { "POST", "/api/clientes" },
        { "PUT", "/api/clientes/1" },
        { "DELETE", "/api/clientes/1" },
        { "POST", "/api/productos" },
        { "PUT", "/api/productos/1" },
        { "DELETE", "/api/productos/1" },
        { "POST", "/api/vendedores" }
    };

    /// <summary>Writes Ventas may run without changing seed data (missing ids, missing Idempotency-Key, invalid body).</summary>
    public static TheoryData<string, string> VentasHarmlessWriteProbes => new()
    {
        { "POST", "/api/payments" },
        { "POST", "/api/payments/999999/anular" },
        { "POST", "/api/payments/999999/allocations/1/reverse" },
        { "POST", "/api/pagos/999999/anular" },
        { "POST", "/api/invoices/999999/anular" },
        { "POST", "/api/facturas/999999/anular" },
        { "POST", "/api/quotes/999999/anular" },
        { "POST", "/api/presupuestos/999999/anular" },
        { "POST", "/api/notas-credito/999999/anular" },
        { "POST", "/api/notas-debito/999999/anular" },
        { "PUT", "/api/clientes/999999" },
        { "DELETE", "/api/clientes/999999" },
        { "PUT", "/api/productos/999999" },
        { "DELETE", "/api/productos/999999" }
    };

    // ---------- helpers ----------

    private static HttpRequestMessage Request(string method, string url, string? role = null, bool anonymous = false, bool mustChangePassword = false)
    {
        var request = new HttpRequestMessage(new HttpMethod(method), url);
        if (anonymous)
        {
            request.Headers.Add(TestAuthenticationHandler.AnonymousHeader, "true");
        }
        if (role is not null)
        {
            request.Headers.Add(TestAuthenticationHandler.RoleHeader, role);
        }
        if (mustChangePassword)
        {
            request.Headers.Add(TestAuthenticationHandler.MustChangePasswordHeader, "true");
        }
        if (method != "GET")
        {
            request.Content = JsonContent.Create(new { });
        }
        return request;
    }

    /// <summary>Counts and key fields of the business tables a rejected write could touch.</summary>
    private async Task<string> SnapshotAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<SPCDbContext>();
        var counts = new[]
        {
            await db.Customers.CountAsync(),
            await db.Products.CountAsync(),
            await db.Invoices.CountAsync(),
            await db.Quotes.CountAsync(),
            await db.CreditNotes.CountAsync(),
            await db.DebitNotes.CountAsync(),
            await db.Payments.CountAsync(),
            await db.PaymentAllocations.CountAsync(),
            await db.DeliveryNotes.CountAsync(),
            await db.SalesReps.CountAsync()
        };
        var customers = await db.Customers.AsNoTracking().OrderBy(c => c.Id)
            .Select(c => $"{c.Id}:{c.CompanyName}:{c.IsActive}").ToListAsync();
        var products = await db.Products.AsNoTracking().OrderBy(p => p.Id)
            .Select(p => $"{p.Id}:{p.Description}:{p.IsActive}").ToListAsync();
        return string.Join("|", counts) + "#" + string.Join(",", customers) + "#" + string.Join(",", products);
    }

    // ---------- anonymous → 401 ----------

    [Theory]
    [MemberData(nameof(ReadProbes))]
    public async Task Anonymous_Get_Returns401(string url)
    {
        var response = await _client.SendAsync(Request("GET", url, anonymous: true));

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized, url);
    }

    [Theory]
    [MemberData(nameof(WriteProbes))]
    public async Task Anonymous_Write_Returns401_AndLeavesDataUnchanged(string method, string url)
    {
        var before = await SnapshotAsync();

        var response = await _client.SendAsync(Request(method, url, anonymous: true));

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized, $"{method} {url}");
        (await SnapshotAsync()).Should().Be(before);
    }

    // ---------- Consulta: read yes, write 403 ----------

    [Theory]
    [MemberData(nameof(ReadProbes))]
    public async Task Consulta_Get_IsAllowed_WithSameStatusAsAdmin(string url)
    {
        var asAdmin = await _client.SendAsync(Request("GET", url, Roles.Admin));
        var asConsulta = await _client.SendAsync(Request("GET", url, Roles.Consulta));

        asConsulta.StatusCode.Should().NotBe(HttpStatusCode.Unauthorized, url);
        asConsulta.StatusCode.Should().NotBe(HttpStatusCode.Forbidden, url);
        asConsulta.StatusCode.Should().Be(asAdmin.StatusCode, url);
    }

    [Theory]
    [InlineData("/api/clientes/all")]
    [InlineData("/api/invoices")]
    [InlineData("/api/payments/search")]
    [InlineData("/api/stock")]
    public async Task Consulta_Get_ReturnsOk(string url)
    {
        var response = await _client.SendAsync(Request("GET", url, Roles.Consulta));

        response.StatusCode.Should().Be(HttpStatusCode.OK, url);
    }

    [Theory]
    [MemberData(nameof(WriteProbes))]
    public async Task Consulta_Write_Returns403_AndLeavesDataUnchanged(string method, string url)
    {
        var before = await SnapshotAsync();

        var response = await _client.SendAsync(Request(method, url, Roles.Consulta));

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden, $"{method} {url}");
        (await SnapshotAsync()).Should().Be(before);
    }

    [Fact]
    public async Task UserWithoutRole_Get_Returns403()
    {
        var response = await _client.SendAsync(Request("GET", "/api/clientes/all", role: "NoSuchRole"));

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    // ---------- Ventas: read and write ----------

    [Theory]
    [MemberData(nameof(VentasHarmlessWriteProbes))]
    public async Task Ventas_Write_PassesAuthorization(string method, string url)
    {
        var response = await _client.SendAsync(Request(method, url, Roles.Ventas));

        response.StatusCode.Should().NotBe(HttpStatusCode.Unauthorized, $"{method} {url}");
        response.StatusCode.Should().NotBe(HttpStatusCode.Forbidden, $"{method} {url}");
    }

    [Fact]
    public async Task Ventas_CreatesCustomer()
    {
        using var request = Request("POST", "/api/clientes", Roles.Ventas);
        request.Content = JsonContent.Create(new CreateCustomerRequest
        {
            CompanyName = "Ventas Authorized SRL",
            CUIT = "30-55555555-5",
            TaxConditionId = 1
        });

        var response = await _client.SendAsync(request);

        response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Ventas_CreatesProduct()
    {
        using var request = Request("POST", "/api/productos", Roles.Ventas);
        request.Content = JsonContent.Create(new { code = "AUTHZ-01", description = "Authorized product", categoryId = 1 });

        var response = await _client.SendAsync(request);

        response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Ventas_CannotCreateSalesRep()
    {
        // Sales reps are created by Admin only.
        using var request = Request("POST", "/api/vendedores", Roles.Ventas);
        request.Content = JsonContent.Create(new { employeeCode = "AUTHZ1", firstName = "Ana", lastName = "Ventas", isActive = true });

        var response = await _client.SendAsync(request);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Admin_CreatesSalesRep()
    {
        using var request = Request("POST", "/api/vendedores", Roles.Admin);
        request.Content = JsonContent.Create(new { employeeCode = "AUTHZ2", firstName = "Ana", lastName = "Admin", isActive = true });

        var response = await _client.SendAsync(request);

        response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
    }

    [Theory]
    [MemberData(nameof(ReadProbes))]
    public async Task Ventas_Get_IsAllowed(string url)
    {
        var response = await _client.SendAsync(Request("GET", url, Roles.Ventas));

        response.StatusCode.Should().NotBe(HttpStatusCode.Unauthorized, url);
        response.StatusCode.Should().NotBe(HttpStatusCode.Forbidden, url);
    }

    // ---------- must_change_password ----------

    [Theory]
    [InlineData("GET", "/api/clientes/all")]
    [InlineData("GET", "/api/license")]
    [InlineData("GET", "/")]
    public async Task MustChangePassword_BusinessGet_Returns403(string method, string url)
    {
        var response = await _client.SendAsync(Request(method, url, Roles.Admin, mustChangePassword: true));

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task MustChangePassword_BusinessWrite_Returns403_AndLeavesDataUnchanged()
    {
        var before = await SnapshotAsync();

        var response = await _client.SendAsync(Request("DELETE", "/api/clientes/1", Roles.Admin, mustChangePassword: true));

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await SnapshotAsync()).Should().Be(before);
    }

    // ---------- policies ----------

    private static ClaimsPrincipal Principal(string? role, bool mustChangePassword = false)
    {
        var claims = new List<Claim> { new(SpcClaimTypes.UserId, "u1"), new(SpcClaimTypes.UserName, "u1") };
        if (role is not null)
        {
            claims.Add(new Claim(SpcClaimTypes.Role, role));
        }
        if (mustChangePassword)
        {
            claims.Add(new Claim(SpcClaimTypes.MustChangePassword, "true"));
        }
        return new ClaimsPrincipal(new ClaimsIdentity(claims, "Test", SpcClaimTypes.UserName, SpcClaimTypes.Role));
    }

    [Theory]
    [InlineData(Policies.ReadAccess, Roles.Consulta, false, true)]
    [InlineData(Policies.ReadAccess, Roles.Ventas, false, true)]
    [InlineData(Policies.ReadAccess, Roles.Admin, false, true)]
    [InlineData(Policies.ReadAccess, Roles.Admin, true, false)]
    [InlineData(Policies.ReadAccess, null, false, false)]
    [InlineData(Policies.WriteAccess, Roles.Consulta, false, false)]
    [InlineData(Policies.WriteAccess, Roles.Ventas, false, true)]
    [InlineData(Policies.WriteAccess, Roles.Admin, false, true)]
    [InlineData(Policies.WriteAccess, Roles.Ventas, true, false)]
    [InlineData(Policies.AdminOnly, Roles.Consulta, false, false)]
    [InlineData(Policies.AdminOnly, Roles.Ventas, false, false)]
    [InlineData(Policies.AdminOnly, Roles.Admin, false, true)]
    [InlineData(Policies.AdminOnly, Roles.Admin, true, false)]
    public async Task Policy_EvaluatesRolesAndMustChangePassword(string policy, string? role, bool mustChangePassword, bool expected)
    {
        var authorization = _factory.Services.GetRequiredService<IAuthorizationService>();

        var result = await authorization.AuthorizeAsync(Principal(role, mustChangePassword), policy);

        result.Succeeded.Should().Be(expected);
    }

    [Fact]
    public async Task FallbackPolicy_IsReadAccess()
    {
        var provider = _factory.Services.GetRequiredService<IAuthorizationPolicyProvider>();
        var authorization = _factory.Services.GetRequiredService<IAuthorizationService>();

        var fallback = await provider.GetFallbackPolicyAsync();

        fallback.Should().NotBeNull();
        (await authorization.AuthorizeAsync(Principal(Roles.Consulta), null, fallback!)).Succeeded.Should().BeTrue();
        (await authorization.AuthorizeAsync(Principal(null), null, fallback!)).Succeeded.Should().BeFalse();
        (await authorization.AuthorizeAsync(Principal(Roles.Admin, mustChangePassword: true), null, fallback!)).Succeeded.Should().BeFalse();
        (await authorization.AuthorizeAsync(new ClaimsPrincipal(new ClaimsIdentity()), null, fallback!)).Succeeded.Should().BeFalse();
    }

    // ---------- every endpoint (regression guard) ----------

    private static readonly string[] AnonymousRoutes =
    [
        "/api/auth/login",
        "/api/auth/login/2fa",
        "/api/auth/login/recovery",
        "/api/auth/refresh"
    ];

    private IReadOnlyList<RouteEndpoint> AllEndpoints()
    {
        _ = _factory.CreateClient();
        return _factory.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>().ToList();
    }

    private static string Describe(RouteEndpoint endpoint) =>
        $"{string.Join(",", endpoint.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods ?? ["*"])} {endpoint.RoutePattern.RawText}";

    private static bool IsAuthRoute(RouteEndpoint endpoint) =>
        endpoint.RoutePattern.RawText!.StartsWith("/api/auth", StringComparison.OrdinalIgnoreCase);

    private static bool IsUserManagementRoute(RouteEndpoint endpoint) =>
        endpoint.RoutePattern.RawText!.StartsWith("/api/users", StringComparison.OrdinalIgnoreCase);

    private static bool IsReadOnly(RouteEndpoint endpoint)
    {
        var methods = endpoint.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods;
        return methods is { Count: > 0 } && methods.All(m => m is "GET" or "HEAD");
    }

    private static IEnumerable<string?> PoliciesOf(RouteEndpoint endpoint) =>
        endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>().Select(data => data.Policy);

    [Fact]
    public void Endpoints_OnlyLoginAndRefreshAreAnonymous()
    {
        var anonymous = AllEndpoints()
            .Where(e => e.Metadata.GetMetadata<IAllowAnonymous>() is not null)
            .Select(e => e.RoutePattern.RawText)
            .ToList();

        anonymous.Should().BeEquivalentTo(AnonymousRoutes);
    }

    [Fact]
    public void Endpoints_EveryNonAnonymousEndpointHasAuthorizationMetadata()
    {
        var missing = AllEndpoints()
            .Where(e => e.Metadata.GetMetadata<IAllowAnonymous>() is null)
            .Where(e => !e.Metadata.GetOrderedMetadata<IAuthorizeData>().Any())
            .Select(Describe)
            .ToList();

        missing.Should().BeEmpty();
    }

    [Fact]
    public void Endpoints_EveryBusinessWriteRequiresWriteAccess_AndEveryBusinessReadRequiresReadAccess()
    {
        var business = AllEndpoints().Where(e => !IsAuthRoute(e) && !IsUserManagementRoute(e)).ToList();

        business.Should().Contain(e => !IsReadOnly(e));
        business.Where(e => !IsReadOnly(e) && !PoliciesOf(e).Contains(Policies.WriteAccess)).Select(Describe)
            .Should().BeEmpty("every non-GET business endpoint requires WriteAccess");
        business.Where(e => IsReadOnly(e) && !PoliciesOf(e).Contains(Policies.ReadAccess)).Select(Describe)
            .Should().BeEmpty("every GET business endpoint requires ReadAccess");
    }

    [Fact]
    public void Endpoints_EveryUserManagementRouteRequiresAdminOnly_AndNoneDeletes()
    {
        var users = AllEndpoints().Where(IsUserManagementRoute).ToList();

        users.Select(Describe).Should().BeEquivalentTo(
        [
            "GET /api/users/",
            "GET /api/users/{id}",
            "POST /api/users/",
            "PUT /api/users/{id}",
            "POST /api/users/{id}/disable",
            "POST /api/users/{id}/enable",
            "POST /api/users/{id}/reset-password",
            "POST /api/users/{id}/reset-2fa",
            "POST /api/users/{id}/unlock"
        ]);
        users.Where(e => !PoliciesOf(e).Contains(Policies.AdminOnly)).Select(Describe)
            .Should().BeEmpty("user management requires AdminOnly on every method, including GET");
        users.Where(e => e.Metadata.GetMetadata<IAllowAnonymous>() is not null).Should().BeEmpty();
    }

    [Fact]
    public void SwaggerDocument_DeclaresBearerScheme()
    {
        _ = _factory.CreateClient();
        var swagger = _factory.Services.GetRequiredService<Swashbuckle.AspNetCore.Swagger.ISwaggerProvider>().GetSwagger("v1");

        swagger.Components!.SecuritySchemes!.Should().ContainKey("Bearer");
        swagger.Security.Should().NotBeNullOrEmpty();
    }
}

/// <summary>
/// Authorization end to end with real JWT access tokens from /api/auth/login (no test scheme involved).
/// </summary>
public class AuthorizationJwtTests : IClassFixture<SPCWebApplicationFactory>
{
    private const string Password = "Compliant1234";

    private readonly SPCWebApplicationFactory _factory;
    private readonly HttpClient _client;

    public AuthorizationJwtTests(SPCWebApplicationFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    private async Task<string> CreateUserAndLoginAsync(string userName, string role, bool mustChangePassword = false)
    {
        using (var scope = _factory.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            await scope.ServiceProvider.GetRequiredService<IRoleSeeder>().SeedAsync();
            var user = new ApplicationUser { UserName = userName, DisplayName = userName, MustChangePassword = mustChangePassword, IsActive = true };
            (await userManager.CreateAsync(user, Password)).Succeeded.Should().BeTrue();
            (await userManager.AddToRoleAsync(user, role)).Succeeded.Should().BeTrue();
        }

        var login = await _client.PostAsJsonAsync("/api/auth/login", new { userName, password = Password });
        login.StatusCode.Should().Be(HttpStatusCode.OK, await login.Content.ReadAsStringAsync());
        return (await login.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("accessToken").GetString()!;
    }

    private Task<HttpResponseMessage> SendAsync(HttpMethod method, string url, string accessToken, object? body = null)
    {
        var request = new HttpRequestMessage(method, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }
        return _client.SendAsync(request);
    }

    private async Task<int> CustomerCountAsync()
    {
        using var scope = _factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<SPCDbContext>().Customers.CountAsync();
    }

    [Fact]
    public async Task ConsultaToken_Get200_Post403_AndLeavesDataUnchanged()
    {
        var token = await CreateUserAndLoginAsync("jwt.consulta", Roles.Consulta);
        var before = await CustomerCountAsync();

        (await SendAsync(HttpMethod.Get, "/api/clientes/all", token)).StatusCode.Should().Be(HttpStatusCode.OK);
        var post = await SendAsync(HttpMethod.Post, "/api/clientes", token,
            new CreateCustomerRequest { CompanyName = "Forbidden SRL", CUIT = "30-66666666-6", TaxConditionId = 1 });

        post.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await CustomerCountAsync()).Should().Be(before);
    }

    [Fact]
    public async Task VentasToken_Post201()
    {
        var token = await CreateUserAndLoginAsync("jwt.ventas", Roles.Ventas);

        var post = await SendAsync(HttpMethod.Post, "/api/clientes", token,
            new CreateCustomerRequest { CompanyName = "Allowed SRL", CUIT = "30-77777777-7", TaxConditionId = 1 });

        post.StatusCode.Should().Be(HttpStatusCode.Created, await post.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task MustChangePasswordToken_BusinessGet403_MeOk()
    {
        var token = await CreateUserAndLoginAsync("jwt.mustchange", Roles.Admin, mustChangePassword: true);

        (await SendAsync(HttpMethod.Get, "/api/clientes/all", token)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await SendAsync(HttpMethod.Get, "/api/license", token)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await SendAsync(HttpMethod.Get, "/api/auth/me", token)).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task InvalidBearerToken_BusinessGet401()
    {
        var response = await SendAsync(HttpMethod.Get, "/api/clientes/all", "not-a-jwt");

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }
}
