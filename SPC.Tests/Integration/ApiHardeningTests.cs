using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using SPC.API.Contracts.Auth;
using SPC.API.Data;
using SPC.API.Data.Identity;
using SPC.API.Services.CurrentAccount;
using SPC.API.Services.Security;
using SPC.Shared.Licensing;
using SPC.Tests.Infrastructure;

namespace SPC.Tests.Integration;

public sealed class ApiHardeningTests
{
    private const string WebOrigin = "https://web.example.test";
    private const string TrustedPeer = "192.0.2.10";
    private const string FirstClient = "198.51.100.11";
    private const string SecondClient = "198.51.100.22";
    private const string PrivateFailure = "Test exception must not be sent over the wire";
    private const string LoginPath = "/api/auth/login";

    [Theory]
    [InlineData(WebOrigin, WebOrigin, true)]
    [InlineData(WebOrigin, "https://web.example.test.attacker.test", false)]
    [InlineData(WebOrigin, "http://web.example.test", false)]
    [InlineData(WebOrigin, "null", false)]
    [InlineData(null, WebOrigin, false)]
    public async Task Cors_only_allows_configured_web_origins(string? configured, string requestOrigin, bool allowed)
    {
        using var factory = new ApiFactory(settings: new() { ["Security:Cors:AllowedOrigins:0"] = configured });
        using var client = CreateClient(factory, "https");
        using var preflight = new HttpRequestMessage(HttpMethod.Options, LoginPath);
        preflight.Headers.Add("Origin", requestOrigin);
        preflight.Headers.Add("Access-Control-Request-Method", "POST");
        preflight.Headers.Add("Access-Control-Request-Headers", "content-type,authorization");

        using var response = await client.SendAsync(preflight);

        AssertStatus(HttpStatusCode.NoContent, response);
        Assert.Equal("", await response.Content.ReadAsStringAsync());
        Assert.Equal(0, factory.LoginCalls);
        Assert.False(response.Headers.Contains("Access-Control-Allow-Credentials"));
        if (allowed)
        {
            Assert.Equal(requestOrigin, Header(response, "Access-Control-Allow-Origin"));
            Assert.Equal("POST", Header(response, "Access-Control-Allow-Methods"));
            var headers = Header(response, "Access-Control-Allow-Headers").Split(',', StringSplitOptions.TrimEntries);
            Assert.Equal(new[] { "authorization", "content-type" }, headers.Order());
        }
        else
        {
            Assert.False(response.Headers.Contains("Access-Control-Allow-Origin"));
            Assert.False(response.Headers.Contains("Access-Control-Allow-Methods"));
            Assert.False(response.Headers.Contains("Access-Control-Allow-Headers"));
        }
    }

    [Fact]
    public async Task Configured_development_web_origin_can_call_api_over_http()
    {
        using var factory = new ApiFactory("Development");
        using var client = CreateClient(factory, "http");
        using var request = LoginRequestMessage();
        request.Headers.Add("Origin", "http://localhost:5065");
        using var response = await client.SendAsync(request);

        await AssertLoginRejected(response);
        Assert.Equal("http://localhost:5065", Header(response, "Access-Control-Allow-Origin"));
        Assert.Equal(1, factory.LoginCalls);
    }

    [Theory]
    [InlineData("Security:Cors:AllowedOrigins:0", "*")]
    [InlineData("Security:Cors:AllowedOrigins:0", "https://web.example.test/path")]
    [InlineData("Security:ForwardedHeaders:KnownProxies:0", "192.0.2.0/24")]
    public void Invalid_security_configuration_fails_startup(string key, string value)
    {
        using var factory = new ApiFactory(settings: new() { [key] = value });

        var exception = Assert.Throws<InvalidOperationException>(() => CreateClient(factory, "https"));

        Assert.Contains(key, exception.Message);
    }

    [Theory]
    [InlineData("Production", null)]
    [InlineData("Staging", "8443")]
    public async Task Non_development_redirects_http_before_processing_login(string environment, string? port)
    {
        using var factory = new ApiFactory(environment, settings: new()
        {
            ["Security:HttpsPort"] = port,
            ["Security:ForwardedHeaders:KnownProxies:0"] = TrustedPeer
        });
        using var client = CreateClient(factory, "http");
        using var request = LoginRequestMessage(path: LoginPath + "?source=web");
        request.Headers.Add("X-Forwarded-Proto", "https");

        using var response = await client.SendAsync(request);

        AssertStatus(HttpStatusCode.TemporaryRedirect, response);
        var authority = port is null ? "api.example.test" : $"api.example.test:{port}";
        Assert.Equal($"https://{authority}{LoginPath}?source=web", response.Headers.Location?.AbsoluteUri);
        Assert.Equal("", await response.Content.ReadAsStringAsync());
        Assert.False(response.Headers.Contains("Strict-Transport-Security"));
        Assert.Equal(0, factory.LoginCalls);
    }

    [Theory]
    [InlineData("Production")]
    [InlineData("Staging")]
    public async Task Non_development_sends_hsts_on_https(string environment)
    {
        using var factory = new ApiFactory(environment);
        using var client = CreateClient(factory, "https");
        using var request = LoginRequestMessage();
        using var response = await client.SendAsync(request);

        await AssertLoginRejected(response);
        Assert.Equal("max-age=2592000", Header(response, "Strict-Transport-Security"));
        Assert.Equal(1, factory.LoginCalls);
    }

    [Theory]
    [InlineData("Production")]
    [InlineData("Staging")]
    [InlineData("Testing")]
    public async Task Non_development_hides_unhandled_exception_details(string environment)
    {
        using var factory = new ApiFactory(environment, failLicense: true);
        using var client = CreateClient(factory, "https");
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/license");
        request.Headers.Add("Accept", "text/plain");

        using var response = await client.SendAsync(request);

        AssertStatus(HttpStatusCode.InternalServerError, response);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("{\"error\":\"An unexpected error occurred.\",\"code\":\"business.unexpected\"}", await response.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData("Development")]
    [InlineData("Testing")]
    public async Task Preserve_local_http_login_and_no_hsts(string environment)
    {
        using var factory = new ApiFactory(environment);
        using var client = CreateClient(factory, "http");
        using var request = LoginRequestMessage();
        using var response = await client.SendAsync(request);

        await AssertLoginRejected(response);
        Assert.Null(response.Headers.Location);
        Assert.False(response.Headers.Contains("Strict-Transport-Security"));
        Assert.Equal(1, factory.LoginCalls);
    }

    [Fact]
    public async Task Preserve_development_exception_diagnostics()
    {
        using var factory = new ApiFactory("Development", failLicense: true);
        using var client = CreateClient(factory, "https");
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/license");
        request.Headers.Add("Accept", "text/plain");
        using var response = await client.SendAsync(request);

        AssertStatus(HttpStatusCode.InternalServerError, response);
        Assert.Equal("text/plain", response.Content.Headers.ContentType?.MediaType);
        Assert.Contains(PrivateFailure, await response.Content.ReadAsStringAsync());
        Assert.False(response.Headers.Contains("Strict-Transport-Security"));
    }

    [Theory]
    [InlineData("Development", HttpStatusCode.OK)]
    [InlineData("Production", HttpStatusCode.NotFound)]
    [InlineData("Testing", HttpStatusCode.NotFound)]
    public async Task Preserve_swagger_json_and_ui_only_in_development(string environment, HttpStatusCode expected)
    {
        using var factory = new ApiFactory(environment);
        using var client = CreateClient(factory, "https");
        using var swagger = await client.GetAsync("/swagger/v1/swagger.json");
        using var ui = await client.GetAsync("/swagger/index.html");

        AssertStatus(expected, swagger);
        AssertStatus(expected, ui);
        if (expected == HttpStatusCode.OK)
        {
            using var document = JsonDocument.Parse(await swagger.Content.ReadAsStringAsync());
            Assert.Equal("SPC API", document.RootElement.GetProperty("info").GetProperty("title").GetString());
            Assert.Contains("Swagger UI", await ui.Content.ReadAsStringAsync());
        }
        else
        {
            Assert.Equal("", await swagger.Content.ReadAsStringAsync());
            Assert.Equal("", await ui.Content.ReadAsStringAsync());
        }
    }

    [Fact]
    public async Task Trusted_forwarder_partitions_login_by_client_and_only_consumes_the_nearest_hop()
    {
        using var factory = new ApiFactory(peer: TrustedPeer, settings: TrustedForwarderSettings());
        using var client = CreateClient(factory, "http");
        using var first = LoginRequestMessage($"{SecondClient}, {FirstClient}", "https");
        using var same = LoginRequestMessage($"203.0.113.17, {FirstClient}", "https");
        using var second = LoginRequestMessage(SecondClient, "https");
        using var firstResponse = await client.SendAsync(first);
        using var sameResponse = await client.SendAsync(same);
        using var secondResponse = await client.SendAsync(second);

        await AssertLoginRejected(firstResponse);
        await AssertLoginLimited(sameResponse);
        await AssertLoginRejected(secondResponse);
        Assert.Equal("max-age=2592000", Header(firstResponse, "Strict-Transport-Security"));
        Assert.Equal(new[] { FirstClient, SecondClient }, factory.LoginAddresses);
    }

    [Fact]
    public async Task Trusted_bff_can_forward_client_ip_without_forwarding_proto_on_direct_https()
    {
        using var factory = new ApiFactory(peer: TrustedPeer, settings: TrustedForwarderSettings());
        using var client = CreateClient(factory, "https");
        using var request = LoginRequestMessage(FirstClient);
        using var response = await client.SendAsync(request);

        await AssertLoginRejected(response);
        Assert.Equal(new[] { FirstClient }, factory.LoginAddresses);
    }

    [Theory]
    [InlineData("192.0.2.20", TrustedPeer)]
    [InlineData("127.0.0.1", TrustedPeer)]
    [InlineData("::1", null)]
    [InlineData(null, TrustedPeer)]
    public async Task Preserve_login_limit_against_untrusted_forwarded_addresses(string? peer, string? configuredProxy)
    {
        using var factory = new ApiFactory(peer: peer, settings: new()
        {
            ["Security:ForwardedHeaders:KnownProxies:0"] = configuredProxy,
            ["Security:RateLimit:LoginPermitLimit"] = "1"
        });
        using var client = CreateClient(factory, "https");
        using var first = LoginRequestMessage(FirstClient);
        using var second = LoginRequestMessage(SecondClient);
        using var firstResponse = await client.SendAsync(first);
        using var secondResponse = await client.SendAsync(second);

        await AssertLoginRejected(firstResponse);
        await AssertLoginLimited(secondResponse);
        Assert.Equal(new[] { peer }, factory.LoginAddresses);
    }

    [Fact]
    public async Task Preserve_unauthenticated_business_endpoint_and_corsless_response()
    {
        using var factory = new ApiFactory();
        using var client = CreateClient(factory, "https");
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/license");
        request.Headers.Add(TestAuthenticationHandler.AnonymousHeader, "true");
        request.Headers.Add("X-Forwarded-For", FirstClient);
        using var response = await client.SendAsync(request);

        AssertStatus(HttpStatusCode.Unauthorized, response);
        Assert.Equal("", await response.Content.ReadAsStringAsync());
        Assert.False(response.Headers.Contains("Access-Control-Allow-Origin"));
    }

    private static Dictionary<string, string?> TrustedForwarderSettings() => new()
    {
        ["Security:ForwardedHeaders:KnownProxies:0"] = TrustedPeer,
        ["Security:RateLimit:LoginPermitLimit"] = "1"
    };

    private static HttpClient CreateClient(ApiFactory factory, string scheme) => factory.CreateClient(new()
    {
        BaseAddress = new Uri($"{scheme}://api.example.test"),
        AllowAutoRedirect = false
    });

    private static HttpRequestMessage LoginRequestMessage(string? address = null, string? proto = null, string path = LoginPath)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, path)
        {
            Content = JsonContent.Create(new { userName = "missing", password = "test-password" })
        };
        if (address is not null) request.Headers.Add("X-Forwarded-For", address);
        if (proto is not null) request.Headers.Add("X-Forwarded-Proto", proto);
        return request;
    }

    private static async Task AssertLoginRejected(HttpResponseMessage response)
    {
        AssertStatus(HttpStatusCode.Unauthorized, response);
        Assert.Equal(
            "{\"error\":\"Usuario o contraseña incorrectos\",\"errors\":null,\"code\":\"auth.invalid_credentials\",\"codes\":null,\"parameters\":null}",
            await response.Content.ReadAsStringAsync());
    }

    private static async Task AssertLoginLimited(HttpResponseMessage response)
    {
        AssertStatus(HttpStatusCode.TooManyRequests, response);
        Assert.Equal("", await response.Content.ReadAsStringAsync());
    }

    private static void AssertStatus(HttpStatusCode expected, HttpResponseMessage response) => Assert.Equal(expected, response.StatusCode);

    private static string Header(HttpResponseMessage response, string name) => Assert.Single(response.Headers.GetValues(name));

    private sealed class ApiFactory(
        string environment = "Production",
        string? peer = "192.0.2.20",
        Dictionary<string, string?>? settings = null,
        bool failLicense = false) : WebApplicationFactory<Program>
    {
        public List<string?> LoginAddresses { get; } = [];
        public int LoginCalls => LoginAddresses.Count;

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment(environment);
            builder.ConfigureAppConfiguration((_, config) =>
            {
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Security:Jwt:SigningKey"] = SPCWebApplicationFactory.TestJwtSigningKey
                });
                if (settings is not null) config.AddInMemoryCollection(settings);
            });
            builder.ConfigureTestServices(services =>
            {
                // Exercise Program in real environments without letting startup access any SQL server.
                services.ConfigureDbContext<SPCDbContext>(PreventDatabaseAccess);
                services.ConfigureDbContext<SPCIdentityDbContext>(PreventDatabaseAccess);
                services.AddScoped(_ => Mock.Of<IDocumentTypeCatalogVerifier>());
                services.AddScoped(_ => Mock.Of<IRoleSeeder>());
                services.AddScoped(_ => Mock.Of<IAdminBootstrapService>());
                services.AddSingleton<IStartupFilter>(new PeerStartupFilter(peer));
                services.AddAuthentication(options => options.DefaultScheme = TestAuthenticationHandler.SchemeName)
                    .AddScheme<AuthenticationSchemeOptions, TestAuthenticationHandler>(TestAuthenticationHandler.SchemeName, null);
                services.AddScoped(_ =>
                {
                    var auth = new Mock<IAuthService>(MockBehavior.Strict);
                    auth.Setup(service => service.LoginAsync(It.IsAny<LoginRequest>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
                        .ReturnsAsync((LoginRequest _, string? ip, CancellationToken _) =>
                        {
                            LoginAddresses.Add(ip);
                            return AuthResult.Fail(AuthFailure.InvalidCredentials);
                        });
                    return auth.Object;
                });
                if (failLicense)
                {
                    var license = new Mock<ILicenseService>();
                    license.Setup(service => service.GetLicenseInfo()).Throws(new InvalidOperationException(PrivateFailure));
                    services.AddSingleton(license.Object);
                }
            });
        }

        private static void PreventDatabaseAccess(DbContextOptionsBuilder options) => options
            .ReplaceService<IMigrator, NoDatabaseMigrator>()
            .AddInterceptors(new DenyConnectionInterceptor());
    }

    public sealed class NoDatabaseMigrator : IMigrator
    {
        public void Migrate(string? targetMigration = null) { }
        public Task MigrateAsync(string? targetMigration = null, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public bool HasPendingModelChanges() => false;
        public string GenerateScript(string? fromMigration = null, string? toMigration = null,
            MigrationsSqlGenerationOptions options = MigrationsSqlGenerationOptions.Default) => throw new NotSupportedException();
    }

    private sealed class DenyConnectionInterceptor : DbConnectionInterceptor
    {
        public override InterceptionResult ConnectionOpening(System.Data.Common.DbConnection connection,
            ConnectionEventData eventData, InterceptionResult result) => throw new InvalidOperationException("SQL is not allowed in hardening tests.");

        public override ValueTask<InterceptionResult> ConnectionOpeningAsync(System.Data.Common.DbConnection connection,
            ConnectionEventData eventData, InterceptionResult result, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("SQL is not allowed in hardening tests.");
    }

    private sealed class PeerStartupFilter(string? peer) : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use((context, continuation) =>
            {
                context.Connection.RemoteIpAddress = peer is null ? null : IPAddress.Parse(peer);
                return continuation(context);
            });
            next(app);
        };
    }
}
