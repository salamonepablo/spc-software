using System.Net;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using SPC.Shared.Security;
using SPC.Tests.Infrastructure;

namespace SPC.Tests.Integration;

/// <summary>
/// Web BFF session (S3, S4, S5): cookie login against a stubbed API, 2FA, must-change-password, roles, PDF proxy,
/// logout and login rate limit.
/// </summary>
public sealed class WebSessionTests : IDisposable
{
    private const string AuthCookie = ".AspNetCore.Cookies";
    private const string DeviceCookie = "spc_device";

    private readonly SpcWebFrontendFactory _factory = new();

    public void Dispose() => _factory.Dispose();

    [Theory]
    [InlineData("/")]
    [InlineData("/clientes")]
    [InlineData("/payments/12")]
    [InlineData("/account")]
    public async Task AnonymousBusinessPage_RedirectsToLoginWithLocalReturnUrl(string path)
    {
        using var browser = _factory.CreateBrowser();

        var response = await browser.GetAsync(path);

        response.StatusCode.Should().Be(HttpStatusCode.Redirect);
        var location = Location(response);
        location.Should().Contain("/login?returnUrl=" + Uri.EscapeDataString(path));
        _factory.Api.Requests.Should().BeEmpty();
    }

    [Theory]
    [InlineData("/login")]
    [InlineData("/access-denied")]
    public async Task LoginAndAccessDeniedPages_AreAnonymous(string path)
    {
        using var browser = _factory.CreateBrowser();

        var response = await browser.GetAsync(path);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task LoginPage_RendersSpanishFormWithAntiforgery()
    {
        using var browser = _factory.CreateBrowser();

        var html = WebUtility.HtmlDecode(await browser.GetStringAsync("/login"));

        html.Should().Contain("Usuario").And.Contain("Contraseña");
        HtmlForms.AntiforgeryToken(html).Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task Login_WrongCredentials_ShowsGenericErrorAndSetsNoAuthCookie()
    {
        _factory.Api.On("POST", "/api/auth/login", _ => new HttpResponseMessage(HttpStatusCode.Unauthorized));
        using var browser = _factory.CreateBrowser();

        var response = await PostLoginAsync(browser, "ana", "mala-clave", returnUrl: "/clientes");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync()).Should().Contain("Usuario o contraseña incorrectos");
        (await response.Content.ReadAsStringAsync()).Should().NotContain("mala-clave");
        SetCookies(response).Should().NotContain(c => c.StartsWith(AuthCookie + "="));
        (await browser.GetAsync("/clientes")).StatusCode.Should().Be(HttpStatusCode.Redirect);
    }

    [Fact]
    public async Task Login_LockedOut_ShowsApiMessageAsIs()
    {
        _factory.Api.OnJson("POST", "/api/auth/login",
            new { error = "Cuenta bloqueada temporalmente. Intente más tarde." }, HttpStatusCode.Unauthorized);
        using var browser = _factory.CreateBrowser();

        var response = await PostLoginAsync(browser, "ana", "mala-clave");

        WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync()).Should().Contain("Cuenta bloqueada temporalmente. Intente más tarde.");
    }

    [Fact]
    public async Task Login_Success_SetsHttpOnlySecureLaxCookie_AndRedirectsToLocalReturnUrl()
    {
        _factory.Api.OnJson("POST", "/api/auth/login", StubApiHandler.Tokens(Roles.Ventas));
        using var browser = _factory.CreateBrowser();

        var response = await PostLoginAsync(browser, "ana", "Secreta12345", returnUrl: "/payments/12?branchId=3");

        response.StatusCode.Should().Be(HttpStatusCode.Redirect);
        Location(response).Should().Be("/payments/12?branchId=3");
        var cookie = SetCookies(response).Single(c => c.StartsWith(AuthCookie + "="));
        cookie.ToLowerInvariant().Should().Contain("httponly").And.Contain("secure").And.Contain("samesite=lax");
        cookie.Should().NotContain("access-1").And.NotContain("refresh-1");

        var login = _factory.Api.Requests.Single(r => r.Path == "/api/auth/login");
        login.Body.Should().Contain("\"userName\":\"ana\"").And.Contain("\"password\":\"Secreta12345\"");
    }

    [Fact]
    public async Task Login_ExternalReturnUrl_IsIgnored()
    {
        _factory.Api.OnJson("POST", "/api/auth/login", StubApiHandler.Tokens(Roles.Ventas));
        using var browser = _factory.CreateBrowser();

        var response = await PostLoginAsync(browser, "ana", "Secreta12345", returnUrl: "https://evil.test/phish");

        response.StatusCode.Should().Be(HttpStatusCode.Redirect);
        Location(response).Should().Be("/");
    }

    [Fact]
    public async Task AuthenticatedPage_CallsApiWithBearerToken()
    {
        _factory.Api.OnJson("GET", "/api/clientes", Array.Empty<object>());
        using var browser = await SignedInBrowserAsync(Roles.Consulta);

        var response = await browser.GetAsync("/clientes");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        _factory.Api.Requests.Where(r => r.Path.StartsWith("/api/clientes"))
            .Should().NotBeEmpty().And.OnlyContain(r => r.Authorization == "Bearer access-1");
    }

    [Fact]
    public async Task TwoFactorLogin_RedirectsToSecondStep_AndRememberDeviceSetsDeviceCookie()
    {
        _factory.Api.OnJson("POST", "/api/auth/login", new { requiresTwoFactor = true, twoFactorToken = "challenge-1" });
        _factory.Api.OnJson("POST", "/api/auth/login/2fa", StubApiHandler.Tokens(Roles.Ventas, deviceToken: "device-1"));
        using var browser = _factory.CreateBrowser();

        var first = await PostLoginAsync(browser, "ana", "Secreta12345", returnUrl: "/quotes");

        first.StatusCode.Should().Be(HttpStatusCode.Redirect);
        Location(first).Should().Be("/login/2fa");
        SetCookies(first).Should().NotContain(c => c.StartsWith(AuthCookie + "="));
        Location(first).Should().NotContain("challenge-1");

        var page = await browser.GetStringAsync("/login/2fa");
        WebUtility.HtmlDecode(page).Should().Contain("Recordar este equipo por 30 días").And.Contain("/login/recovery");

        var second = await browser.PostAsync("/login/2fa", Form(page, "twofactor", new()
        {
            ["Input.Code"] = "123456",
            ["Input.RememberDevice"] = "true"
        }));

        second.StatusCode.Should().Be(HttpStatusCode.Redirect);
        Location(second).Should().Be("/quotes");
        var cookies = SetCookies(second);
        cookies.Should().Contain(c => c.StartsWith(AuthCookie + "="));
        var device = cookies.Single(c => c.StartsWith(DeviceCookie + "="));
        device.ToLowerInvariant().Should().Contain("httponly").And.Contain("secure").And.Contain("expires=");

        var verify = _factory.Api.Requests.Single(r => r.Path == "/api/auth/login/2fa");
        verify.Body.Should().Contain("\"twoFactorToken\":\"challenge-1\"").And.Contain("\"code\":\"123456\"")
            .And.Contain("\"rememberDevice\":true");
    }

    [Fact]
    public async Task RememberedDevice_IsSentWithTheNextLogin()
    {
        _factory.Api.OnJson("POST", "/api/auth/login", new { requiresTwoFactor = true, twoFactorToken = "challenge-1" });
        _factory.Api.OnJson("POST", "/api/auth/login/2fa", StubApiHandler.Tokens(Roles.Ventas, deviceToken: "device-1"));
        _factory.Api.On("POST", "/api/auth/logout", _ => new HttpResponseMessage(HttpStatusCode.NoContent));
        using var browser = _factory.CreateBrowser();
        await PostLoginAsync(browser, "ana", "Secreta12345");
        var page = await browser.GetStringAsync("/login/2fa");
        await browser.PostAsync("/login/2fa", Form(page, "twofactor", new() { ["Input.Code"] = "123456", ["Input.RememberDevice"] = "true" }));
        await PostLogoutAsync(browser);

        _factory.Api.OnJson("POST", "/api/auth/login", StubApiHandler.Tokens(Roles.Ventas));
        await PostLoginAsync(browser, "ana", "Secreta12345");

        _factory.Api.Requests.Where(r => r.Path == "/api/auth/login").Last().Body.Should().Contain("\"deviceToken\":\"device-1\"");
    }

    [Fact]
    public async Task TwoFactorPage_WithoutPendingChallenge_RedirectsToLogin()
    {
        using var browser = _factory.CreateBrowser();

        var response = await browser.GetAsync("/login/2fa");

        response.StatusCode.Should().Be(HttpStatusCode.Redirect);
        Location(response).Should().StartWith("/login");
    }

    [Fact]
    public async Task RecoveryCodeLogin_SignsIn()
    {
        _factory.Api.OnJson("POST", "/api/auth/login", new { requiresTwoFactor = true, twoFactorToken = "challenge-1" });
        _factory.Api.OnJson("POST", "/api/auth/login/recovery", StubApiHandler.Tokens(Roles.Ventas));
        using var browser = _factory.CreateBrowser();
        await PostLoginAsync(browser, "ana", "Secreta12345");

        var page = await browser.GetStringAsync("/login/recovery");
        var response = await browser.PostAsync("/login/recovery", Form(page, "recovery", new() { ["Input.RecoveryCode"] = "ABCD-EFGH" }));

        response.StatusCode.Should().Be(HttpStatusCode.Redirect);
        SetCookies(response).Should().Contain(c => c.StartsWith(AuthCookie + "="));
        _factory.Api.Requests.Single(r => r.Path == "/api/auth/login/recovery").Body
            .Should().Contain("\"recoveryCode\":\"ABCD-EFGH\"").And.Contain("\"twoFactorToken\":\"challenge-1\"");
    }

    [Fact]
    public async Task MustChangePassword_RedirectsEveryPageToChangePassword_UntilChanged()
    {
        _factory.Api.OnJson("POST", "/api/auth/login", StubApiHandler.Tokens(Roles.Admin, mustChangePassword: true));
        _factory.Api.OnJson("POST", "/api/auth/change-password",
            StubApiHandler.Tokens(Roles.Admin, accessToken: "access-2", refreshToken: "refresh-2"));
        _factory.Api.OnJson("GET", "/api/clientes", Array.Empty<object>());
        using var browser = _factory.CreateBrowser();

        var login = await PostLoginAsync(browser, "ana", "Inicial12345", returnUrl: "/clientes");
        Location(login).Should().Be("/account/change-password");

        var blocked = await browser.GetAsync("/clientes");
        blocked.StatusCode.Should().Be(HttpStatusCode.Redirect);
        Location(blocked).Should().Be("/account/change-password");
        Location(await browser.GetAsync("/users")).Should().Be("/account/change-password");

        var page = await browser.GetStringAsync("/account/change-password");
        var changed = await browser.PostAsync("/account/change-password", Form(page, "change-password", new()
        {
            ["Input.CurrentPassword"] = "Inicial12345",
            ["Input.NewPassword"] = "NuevaClave12345",
            ["Input.ConfirmPassword"] = "NuevaClave12345"
        }));

        changed.StatusCode.Should().Be(HttpStatusCode.Redirect);
        _factory.Api.Requests.Single(r => r.Path == "/api/auth/change-password").Authorization.Should().Be("Bearer access-1");
        (await browser.GetAsync("/clientes")).StatusCode.Should().Be(HttpStatusCode.OK);
        _factory.Api.Requests.Last(r => r.Path == "/api/clientes").Authorization.Should().Be("Bearer access-2");
    }

    [Fact]
    public async Task ChangePassword_ApiPolicyError_IsShownAsIs()
    {
        _factory.Api.OnJson("POST", "/api/auth/login", StubApiHandler.Tokens(Roles.Admin, mustChangePassword: true));
        _factory.Api.OnJson("POST", "/api/auth/change-password",
            new { error = "No se pudo cambiar la contraseña", errors = new[] { "La contraseña debe tener al menos 12 caracteres." } },
            HttpStatusCode.BadRequest);
        using var browser = _factory.CreateBrowser();
        await PostLoginAsync(browser, "ana", "Inicial12345");

        var page = await browser.GetStringAsync("/account/change-password");
        var response = await browser.PostAsync("/account/change-password", Form(page, "change-password", new()
        {
            ["Input.CurrentPassword"] = "Inicial12345",
            ["Input.NewPassword"] = "corta",
            ["Input.ConfirmPassword"] = "corta"
        }));

        var html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
        html.Should().Contain("No se pudo cambiar la contraseña").And.Contain("La contraseña debe tener al menos 12 caracteres.");
    }

    [Fact]
    public async Task Consulta_CannotOpenUsersOrCreatePages_AndSeesNoWriteActions()
    {
        _factory.Api.OnJson("GET", "/api/clientes", Array.Empty<object>());
        using var browser = await SignedInBrowserAsync(Roles.Consulta);

        var users = await browser.GetAsync("/users");
        users.StatusCode.Should().Be(HttpStatusCode.Redirect);
        Location(users).Should().Contain("/access-denied");

        Location(await browser.GetAsync("/clientes/nuevo")).Should().Contain("/access-denied");

        var list = await browser.GetStringAsync("/clientes");
        list.Should().NotContain("href=\"/clientes/nuevo\"").And.NotContain("Nuevo cliente").And.NotContain(">Usuarios<");
        _factory.Api.Requests.Should().NotContain(r => r.Path.StartsWith("/api/users"));
    }

    [Fact]
    public async Task Ventas_SeesWriteActionsButNotUsers()
    {
        _factory.Api.OnJson("GET", "/api/clientes", Array.Empty<object>());
        using var browser = await SignedInBrowserAsync(Roles.Ventas);

        var list = await browser.GetStringAsync("/clientes");

        list.Should().Contain("href=\"/clientes/nuevo\"").And.NotContain(">Usuarios<");
        Location(await browser.GetAsync("/users")).Should().Contain("/access-denied");
    }

    [Fact]
    public async Task Admin_CanOpenUsersPage_WhichListsUsersFromTheApi()
    {
        _factory.Api.OnJson("GET", "/api/users", new[]
        {
            new
            {
                id = "u-2", userName = "carla", displayName = "Carla Gómez", roles = new[] { Roles.Consulta }, isActive = true,
                twoFactorEnabled = true, mustChangePassword = false, lockedOutUntilUtc = (DateTime?)null, salesRepId = (int?)null,
                createdAtUtc = DateTime.UtcNow
            }
        });
        using var browser = await SignedInBrowserAsync(Roles.Admin);

        var response = await browser.GetAsync("/users");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
        html.Should().Contain("Usuarios").And.Contain("carla").And.Contain("Carla Gómez");
        _factory.Api.Requests.Single(r => r.Path == "/api/users").Authorization.Should().Be("Bearer access-1");
    }

    [Fact]
    public async Task Layout_ShowsDisplayNameAccountAndLogout()
    {
        using var browser = await SignedInBrowserAsync(Roles.Admin);

        var html = WebUtility.HtmlDecode(await browser.GetStringAsync("/"));

        html.Should().Contain("Ana Pérez").And.Contain("Mi cuenta").And.Contain("Cerrar sesión").And.Contain(">Usuarios<");
    }

    [Theory]
    [InlineData("/print/delivery-notes/42")]
    [InlineData("/print/payments/7/receipt?format=Official")]
    public async Task PrintRoute_Anonymous_RedirectsToLogin(string path)
    {
        using var browser = _factory.CreateBrowser();

        var response = await browser.GetAsync(path);

        response.StatusCode.Should().Be(HttpStatusCode.Redirect);
        Location(response).Should().Contain("/login?returnUrl=");
        _factory.Api.Requests.Should().BeEmpty();
    }

    [Theory]
    [InlineData("/print/delivery-notes/42", "/api/delivery-notes/42/pdf", "", "inline; filename=remito-42.pdf")]
    [InlineData("/print/delivery-notes/42?download=true", "/api/delivery-notes/42/pdf/download", "", "attachment; filename=remito-42.pdf")]
    [InlineData("/print/payments/7/receipt?format=X", "/api/payments/7/receipt/pdf", "?format=X", "inline; filename=recibo-7.pdf")]
    [InlineData("/print/payments/7/receipt?format=Official&download=true", "/api/payments/7/receipt/pdf/download", "?format=Official", "attachment; filename=recibo-7.pdf")]
    public async Task PrintRoute_Authenticated_StreamsApiPdfWithBearerToken(string path, string apiPath, string apiQuery, string disposition)
    {
        var pdf = Encoding.ASCII.GetBytes("%PDF-1.7 test");
        _factory.Api.On("GET", apiPath, _ =>
        {
            var content = new ByteArrayContent(pdf);
            content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/pdf");
            content.Headers.ContentDisposition = System.Net.Http.Headers.ContentDispositionHeaderValue.Parse(disposition);
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = content };
        });
        using var browser = await SignedInBrowserAsync(Roles.Consulta);

        var response = await browser.GetAsync(path);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/pdf");
        response.Content.Headers.ContentDisposition!.ToString().Should().Be(disposition);
        (await response.Content.ReadAsByteArrayAsync()).Should().Equal(pdf);
        var call = _factory.Api.Requests.Single(r => r.Path == apiPath);
        call.Authorization.Should().Be("Bearer access-1");
        call.Query.Should().Be(apiQuery);
    }

    [Fact]
    public async Task PrintRoute_ApiNotFound_Returns404()
    {
        using var browser = await SignedInBrowserAsync(Roles.Consulta);

        var response = await browser.GetAsync("/print/delivery-notes/999");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Logout_RevokesApiSession_ClearsAuthCookie_AndKeepsRememberedDevice()
    {
        _factory.Api.OnJson("POST", "/api/auth/login", new { requiresTwoFactor = true, twoFactorToken = "challenge-1" });
        _factory.Api.OnJson("POST", "/api/auth/login/2fa", StubApiHandler.Tokens(Roles.Ventas, deviceToken: "device-1"));
        _factory.Api.On("POST", "/api/auth/logout", _ => new HttpResponseMessage(HttpStatusCode.NoContent));
        using var browser = _factory.CreateBrowser();
        await PostLoginAsync(browser, "ana", "Secreta12345");
        var page = await browser.GetStringAsync("/login/2fa");
        await browser.PostAsync("/login/2fa", Form(page, "twofactor", new() { ["Input.Code"] = "123456", ["Input.RememberDevice"] = "true" }));

        var response = await PostLogoutAsync(browser);

        response.StatusCode.Should().Be(HttpStatusCode.Redirect);
        Location(response).Should().StartWith("/login");
        var cookies = SetCookies(response);
        cookies.Should().Contain(c => c.StartsWith(AuthCookie + "=;"));
        cookies.Should().NotContain(c => c.StartsWith(DeviceCookie + "="));
        var logout = _factory.Api.Requests.Single(r => r.Path == "/api/auth/logout");
        logout.Authorization.Should().Be("Bearer access-1");
        logout.Body.Should().Contain("\"refreshToken\":\"refresh-1\"");
        (await browser.GetAsync("/clientes")).StatusCode.Should().Be(HttpStatusCode.Redirect);
    }

    [Fact]
    public async Task Logout_WithoutAntiforgeryToken_IsRejected()
    {
        using var browser = await SignedInBrowserAsync(Roles.Ventas);

        var response = await browser.PostAsync("/logout", new FormUrlEncodedContent([]));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        _factory.Api.Requests.Should().NotContain(r => r.Path == "/api/auth/logout");
    }

    [Fact]
    public async Task MissingServerSideTokens_SignsOutAndRedirectsToLogin()
    {
        using var browser = await SignedInBrowserAsync(Roles.Ventas);
        (await browser.GetAsync("/clientes")).StatusCode.Should().Be(HttpStatusCode.OK);

        // Same effect as a Web restart: the cookie is still valid but the server-side token entry is gone.
        ((MemoryCache)_factory.Services.GetRequiredService<IMemoryCache>()).Compact(1.0);

        var response = await browser.GetAsync("/clientes");

        response.StatusCode.Should().Be(HttpStatusCode.Redirect);
        Location(response).Should().Contain("/login?returnUrl=");
        SetCookies(response).Should().Contain(c => c.StartsWith(AuthCookie + "=;"));
    }

    [Fact]
    public async Task LoginRateLimit_RejectsBurstWithFriendlyMessage()
    {
        using var factory = new SpcWebFrontendFactory(new() { ["Security:RateLimit:LoginPermitLimit"] = "2" });
        factory.Api.On("POST", "/api/auth/login", _ => new HttpResponseMessage(HttpStatusCode.Unauthorized));
        using var browser = factory.CreateBrowser();

        await PostLoginAsync(browser, "ana", "x");
        await PostLoginAsync(browser, "ana", "x");
        var third = await PostLoginAsync(browser, "ana", "x");

        third.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
        WebUtility.HtmlDecode(await third.Content.ReadAsStringAsync()).Should().Contain("Demasiados intentos");
        factory.Api.Requests.Count(r => r.Path == "/api/auth/login").Should().Be(2);
    }

    private async Task<HttpClient> SignedInBrowserAsync(string role)
    {
        _factory.Api.OnJson("POST", "/api/auth/login", StubApiHandler.Tokens(role));
        var browser = _factory.CreateBrowser();
        var response = await PostLoginAsync(browser, "ana", "Secreta12345");
        response.StatusCode.Should().Be(HttpStatusCode.Redirect, "login should succeed");
        return browser;
    }

    private static async Task<HttpResponseMessage> PostLoginAsync(HttpClient browser, string userName, string password, string? returnUrl = null)
    {
        var path = returnUrl is null ? "/login" : $"/login?returnUrl={Uri.EscapeDataString(returnUrl)}";
        var page = await browser.GetStringAsync(path);
        return await browser.PostAsync(path, Form(page, "login", new()
        {
            ["Input.UserName"] = userName,
            ["Input.Password"] = password
        }));
    }

    private static async Task<HttpResponseMessage> PostLogoutAsync(HttpClient browser)
    {
        var page = await browser.GetStringAsync("/account/change-password");
        return await browser.PostAsync("/logout", Form(page, null, new()));
    }

    private static FormUrlEncodedContent Form(string page, string? formName, Dictionary<string, string> fields)
    {
        fields["__RequestVerificationToken"] = HtmlForms.AntiforgeryToken(page);
        if (formName is not null)
        {
            fields["_handler"] = formName;
        }

        return new FormUrlEncodedContent(fields);
    }

    /// <summary>
    /// Redirect target as a local path; absolute redirects must stay on the Web host.
    /// </summary>
    private static string Location(HttpResponseMessage response)
    {
        var location = response.Headers.Location ?? throw new InvalidOperationException($"No Location header ({response.StatusCode})");
        if (!location.IsAbsoluteUri)
        {
            return location.OriginalString;
        }

        location.Host.Should().Be("localhost", "redirects must not leave the Web host");
        return location.PathAndQuery;
    }

    private static IReadOnlyList<string> SetCookies(HttpResponseMessage response) =>
        response.Headers.TryGetValues("Set-Cookie", out var values) ? values.ToList() : [];
}
