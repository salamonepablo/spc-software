using System.Net;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using SPC.Shared.Security;
using SPC.Tests.Infrastructure;

namespace SPC.Tests.Integration;

public sealed class WebHardeningTests
{
    [Fact]
    public async Task LoginPage_HasBrowserProtections_AndRendersTheExistingBlazorForm()
    {
        using var factory = new SpcWebFrontendFactory();
        using var browser = factory.CreateBrowser();
        using var response = await browser.GetAsync("/login");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Headers.GetValues("X-Content-Type-Options").Should().Equal("nosniff");
        response.Headers.GetValues("X-Frame-Options").Should().Equal("DENY");
        response.Headers.GetValues("Referrer-Policy").Should().Equal("no-referrer");
        var csp = response.Headers.GetValues("Content-Security-Policy").SelectMany(policy => policy.Split("; "));
        csp.Should().Contain(["frame-ancestors 'none'", "form-action 'self'", "object-src 'none'",
            "base-uri 'self'", "img-src 'self' data:", "connect-src 'self'"]);
        response.Headers.CacheControl!.NoStore.Should().BeTrue();
        var html = await response.Content.ReadAsStringAsync();
        html.Should().Contain("Usuario").And.Contain("blazor.web").And.Contain("importmap");
        HtmlForms.AntiforgeryToken(html).Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task StaticCss_RemainsCacheable()
    {
        using var factory = new SpcWebFrontendFactory();
        using var browser = factory.CreateBrowser();
        using var response = await browser.GetAsync("/app.css");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.MediaType.Should().Be("text/css");
        (response.Headers.CacheControl?.NoStore ?? false).Should().BeFalse();
        response.Headers.ETag.Should().NotBeNull();
    }

    [Fact]
    public async Task LoginRateLimitAndAnonymousSessionRedirects_AreNotStored()
    {
        using var factory = new SpcWebFrontendFactory(new() { ["Security:RateLimit:LoginPermitLimit"] = "1" });
        factory.Api.On("POST", "/api/auth/login", _ => new HttpResponseMessage(HttpStatusCode.Unauthorized));
        using var browser = factory.CreateBrowser();

        using var first = await PostLoginAsync(browser);
        first.StatusCode.Should().Be(HttpStatusCode.OK);
        first.Headers.CacheControl!.NoStore.Should().BeTrue();
        first.Headers.TryGetValues("Set-Cookie", out var cookies);
        (cookies ?? []).Should().NotContain(value => value.StartsWith(".AspNetCore.Cookies="));

        using var rejected = await PostLoginAsync(browser);
        rejected.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
        (rejected.Headers.CacheControl?.NoStore ?? false).Should().BeTrue();
        (await rejected.Content.ReadAsStringAsync()).Should().Contain("Demasiados intentos");
        factory.Api.Requests.Should().ContainSingle(request => request.Path == "/api/auth/login");

        using var redirect = await browser.GetAsync("/account");
        redirect.StatusCode.Should().Be(HttpStatusCode.Redirect);
        redirect.Headers.Location!.PathAndQuery.Should().Be("/login?returnUrl=%2Faccount");
        (redirect.Headers.CacheControl?.NoStore ?? false).Should().BeTrue();
    }

    [Fact]
    public async Task AuthenticatedAccountAndLogout_AreNotStored_AndSessionIsRevoked()
    {
        using var factory = new SpcWebFrontendFactory();
        factory.Api.OnJson("POST", "/api/auth/login", StubApiHandler.Tokens(Roles.Ventas));
        factory.Api.On("POST", "/api/auth/logout", _ => new HttpResponseMessage(HttpStatusCode.NoContent));
        using var browser = factory.CreateBrowser();
        using var login = await PostLoginAsync(browser);
        login.StatusCode.Should().Be(HttpStatusCode.Redirect);
        (login.Headers.CacheControl?.NoStore ?? false).Should().BeTrue();
        login.Headers.GetValues("Set-Cookie").Should().Contain(value => value.StartsWith(".AspNetCore.Cookies=")
            && value.Contains("secure;", StringComparison.OrdinalIgnoreCase) && value.Contains("httponly", StringComparison.OrdinalIgnoreCase));

        using var account = await browser.GetAsync("/account");
        account.StatusCode.Should().Be(HttpStatusCode.OK);
        (account.Headers.CacheControl?.NoStore ?? false).Should().BeTrue();
        var accountHtml = await account.Content.ReadAsStringAsync();
        WebUtility.HtmlDecode(accountHtml).Should().Contain("Ana Pérez").And.Contain("<!--Blazor:");
        account.Headers.GetValues("Content-Security-Policy").Should().Contain(policy =>
            policy.Contains("img-src 'self' data:") && policy.Contains("connect-src 'self'"));

        using var negotiation = await browser.PostAsync("/_blazor/negotiate?negotiateVersion=1", null);
        negotiation.StatusCode.Should().Be(HttpStatusCode.OK);
        (negotiation.Headers.CacheControl?.NoStore ?? false).Should().BeTrue();
        (await negotiation.Content.ReadAsStringAsync()).Should().Contain("\"transport\":\"WebSockets\"");

        using var form = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = HtmlForms.AntiforgeryToken(accountHtml)
        });
        using var logout = await browser.PostAsync("/logout", form);
        logout.StatusCode.Should().Be(HttpStatusCode.Redirect);
        logout.Headers.Location!.OriginalString.Should().Be("/login");
        (logout.Headers.CacheControl?.NoStore ?? false).Should().BeTrue();
        logout.Headers.GetValues("Set-Cookie").Should().Contain(value => value.StartsWith(".AspNetCore.Cookies=;"));
        factory.Api.Requests.Should().ContainSingle(request => request.Path == "/api/auth/logout" && request.Authorization == "Bearer access-1");
        using var afterLogout = await browser.GetAsync("/account");
        afterLogout.StatusCode.Should().Be(HttpStatusCode.Redirect);
    }

    [Fact]
    public async Task PrintPdf_StillStreamsInline_AndErrorsAndRedirectsAreNotStored()
    {
        using var factory = new SpcWebFrontendFactory();
        factory.Api.OnJson("POST", "/api/auth/login", StubApiHandler.Tokens(Roles.Consulta));
        factory.Api.On("GET", "/api/delivery-notes/42/pdf", _ =>
        {
            var content = new ByteArrayContent("%PDF-1.7 example"u8.ToArray());
            content.Headers.ContentType = new("application/pdf");
            content.Headers.ContentDisposition = new("inline") { FileName = "remito-42.pdf" };
            return new(HttpStatusCode.OK) { Content = content };
        });
        using var browser = factory.CreateBrowser();
        using var anonymous = await browser.GetAsync("/print/delivery-notes/42");
        anonymous.StatusCode.Should().Be(HttpStatusCode.Redirect);
        anonymous.Headers.Location!.PathAndQuery.Should().Be("/login?returnUrl=%2Fprint%2Fdelivery-notes%2F42");
        factory.Api.Requests.Should().BeEmpty();

        using var login = await PostLoginAsync(browser);
        login.StatusCode.Should().Be(HttpStatusCode.Redirect);
        using var pdf = await browser.GetAsync("/print/delivery-notes/42");
        pdf.StatusCode.Should().Be(HttpStatusCode.OK);
        pdf.Content.Headers.ContentType!.MediaType.Should().Be("application/pdf");
        pdf.Content.Headers.ContentDisposition!.ToString().Should().Be("inline; filename=remito-42.pdf");
        (await pdf.Content.ReadAsByteArrayAsync()).Should().Equal("%PDF-1.7 example"u8.ToArray());
        (pdf.Headers.CacheControl?.NoStore ?? false).Should().BeTrue();
        pdf.Headers.Contains("Content-Security-Policy").Should().BeFalse();
        factory.Api.Requests.Should().ContainSingle(request => request.Path == "/api/delivery-notes/42/pdf" && request.Authorization == "Bearer access-1");

        using var missing = await browser.GetAsync("/print/delivery-notes/43");
        missing.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (missing.Headers.CacheControl?.NoStore ?? false).Should().BeTrue();
        (anonymous.Headers.CacheControl?.NoStore ?? false).Should().BeTrue();
    }

    [Fact]
    public async Task ForwardedHttps_IsAcceptedOnlyFromTheConfiguredProxy_AndDoesNotTrustForwardedHost()
    {
        using var factory = new SpcWebFrontendFactory(new()
        {
            ["Security:ReverseProxy:KnownProxies:0"] = "192.0.2.10",
            ["https_port"] = "443"
        });

        var trusted = await SendFromProxyAsync(factory, "192.0.2.10");
        trusted.Response.StatusCode.Should().Be(StatusCodes.Status200OK);
        trusted.Request.Scheme.Should().Be("https");
        trusted.Request.Host.Value.Should().Be("spc.example");
        trusted.Connection.RemoteIpAddress.Should().Be(IPAddress.Parse("198.51.100.12"));
        trusted.Response.Headers.StrictTransportSecurity.ToString().Should().Be("max-age=2592000");

        var untrusted = await SendFromProxyAsync(factory, "192.0.2.11");
        untrusted.Response.StatusCode.Should().Be(StatusCodes.Status307TemporaryRedirect);
        untrusted.Response.Headers.Location.ToString().Should().Be("https://spc.example/login");
        untrusted.Response.Headers.StrictTransportSecurity.ToString().Should().BeEmpty();
        untrusted.Connection.RemoteIpAddress.Should().Be(IPAddress.Parse("192.0.2.11"));
    }

    [Fact]
    public async Task ForwardedHeaders_AreIgnoredWhenNoProxyIsConfigured_EvenForLoopback()
    {
        using var factory = new SpcWebFrontendFactory(new() { ["https_port"] = "443" });

        var direct = await SendFromProxyAsync(factory, "127.0.0.1");

        direct.Response.StatusCode.Should().Be(StatusCodes.Status307TemporaryRedirect);
        direct.Response.Headers.Location.ToString().Should().Be("https://spc.example/login");
        direct.Connection.RemoteIpAddress.Should().Be(IPAddress.Loopback);
    }

    [Fact]
    public async Task ConfiguredDataProtectionRing_PreservesAnUnexpiredTwoFactorChallengeAcrossWebHosts()
    {
        var directory = Directory.CreateTempSubdirectory("spc-web-key-test-");
        try
        {
            var settings = new Dictionary<string, string?> { ["Security:DataProtection:KeyRingPath"] = directory.FullName };
            string challenge;
            using (var firstHost = new SpcWebFrontendFactory(settings))
            {
                firstHost.Api.OnJson("POST", "/api/auth/login", new { requiresTwoFactor = true, twoFactorToken = "challenge-1" });
                using var firstBrowser = firstHost.CreateBrowser();
                using var login = await PostLoginAsync(firstBrowser);
                login.StatusCode.Should().Be(HttpStatusCode.Redirect);
                login.Headers.Location!.PathAndQuery.Should().Be("/login/2fa");
                var cookie = login.Headers.GetValues("Set-Cookie").Single(value => value.StartsWith("spc_2fa="));
                cookie.Should().NotContain("challenge-1").And.Contain("samesite=strict");
                challenge = cookie.Split(';')[0];
                directory.EnumerateFiles().Should().NotBeEmpty("the configured key directory must be used");
                (login.Headers.CacheControl?.NoStore ?? false).Should().BeTrue();
            }
            using var nextHost = new SpcWebFrontendFactory(settings);
            using var nextBrowser = nextHost.CreateBrowser();
            using var request = new HttpRequestMessage(HttpMethod.Get, "/login/2fa");
            request.Headers.Add("Cookie", challenge);
            using var page = await nextBrowser.SendAsync(request);
            page.StatusCode.Should().Be(HttpStatusCode.OK);
            (page.Headers.CacheControl?.NoStore ?? false).Should().BeTrue();
            var html = await page.Content.ReadAsStringAsync();
            html.Should().Contain("/login/recovery").And.NotContain("challenge-1");
            HtmlForms.AntiforgeryToken(html).Should().NotBeNullOrWhiteSpace();
            nextHost.Api.Requests.Should().BeEmpty();
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    private static Task<HttpContext> SendFromProxyAsync(SpcWebFrontendFactory factory, string peer) =>
        factory.Server.SendAsync(context =>
        {
            context.Connection.RemoteIpAddress = IPAddress.Parse(peer);
            context.Request.Method = HttpMethods.Get;
            context.Request.Scheme = "http";
            context.Request.Host = new HostString("spc.example");
            context.Request.Path = "/login";
            context.Request.Headers["X-Forwarded-For"] = "198.51.100.99, 198.51.100.12";
            context.Request.Headers["X-Forwarded-Proto"] = "http, https";
            context.Request.Headers["X-Forwarded-Host"] = "other.example";
        });

    private static async Task<HttpResponseMessage> PostLoginAsync(HttpClient browser)
    {
        var html = await browser.GetStringAsync("/login");
        using var form = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = HtmlForms.AntiforgeryToken(html),
            ["_handler"] = "login",
            ["Input.UserName"] = "ana",
            ["Input.Password"] = "Example12345"
        });
        return await browser.PostAsync("/login", form);
    }
}
