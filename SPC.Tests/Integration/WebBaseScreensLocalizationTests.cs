using System.Net;
using System.Text.RegularExpressions;
using FluentAssertions;
using SPC.Shared.Security;
using SPC.Tests.Infrastructure;

namespace SPC.Tests.Integration;

/// <summary>
/// Base screens in Spanish and English (i18n S1, S2, S5): login, menu, "Mi cuenta", not found, the language selector
/// of the top bar and the two review advisories of the foundation (stale culture cookie, stale language claim).
/// </summary>
public sealed partial class WebBaseScreensLocalizationTests : IDisposable
{
    private const string CultureCookieName = ".AspNetCore.Culture";
    private const string EnglishCultureCookie = CultureCookieName + "=c%3Den-US%7Cuic%3Den-US";

    private readonly SpcWebFrontendFactory _factory = new();
    private readonly List<IDisposable> _disposables = [];

    public void Dispose()
    {
        _disposables.ForEach(disposable => disposable.Dispose());
        _factory.Dispose();
    }

    [GeneratedRegex("<html[^>]*lang=\"(?<lang>[^\"]+)\"")]
    private static partial Regex HtmlLang();

    public static TheoryData<string> Languages()
    {
        var data = new TheoryData<string>();
        foreach (var language in SupportedLanguages.All)
        {
            data.Add(language);
        }

        return data;
    }

    private static string LangOf(string html) => HtmlLang().Match(html).Groups["lang"].Value;

    private static async Task<string> GetHtmlAsync(HttpClient browser, string path, string? acceptLanguage = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        if (acceptLanguage is not null)
        {
            request.Headers.TryAddWithoutValidation("Accept-Language", acceptLanguage);
        }

        using var response = await browser.SendAsync(request);
        return WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
    }

    private static IEnumerable<string> SetCookies(HttpResponseMessage response) =>
        response.Headers.TryGetValues("Set-Cookie", out var values) ? values : [];

    private static void StubCurrentUser(StubApiHandler api, string? preferredLanguage) =>
        api.OnJson("GET", "/api/auth/me", new
        {
            id = "user-1", userName = "ana", displayName = "Ana Pérez", roles = new[] { "Admin" },
            mustChangePassword = false, twoFactorEnabled = false, preferredLanguage
        });

    private async Task<HttpClient> SignedInBrowserAsync(string? preferredLanguage, SpcWebFrontendFactory? factory = null)
    {
        factory ??= _factory;
        factory.Api.OnJson("POST", "/api/auth/login", StubApiHandler.Tokens("Admin", preferredLanguage: preferredLanguage));
        StubCurrentUser(factory.Api, preferredLanguage);
        var browser = factory.CreateBrowser();
        _disposables.Add(browser);
        var response = await PostLoginAsync(browser);
        response.StatusCode.Should().Be(HttpStatusCode.Redirect);
        return browser;
    }

    private static async Task<HttpResponseMessage> PostLoginAsync(
        HttpClient browser, string? cultureCookie = null, string userName = "ana", string password = "Secreta12345",
        string? acceptLanguage = null)
    {
        var page = await browser.GetStringAsync("/login");
        using var request = new HttpRequestMessage(HttpMethod.Post, "/login")
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["Input.UserName"] = userName,
                ["Input.Password"] = password,
                ["__RequestVerificationToken"] = HtmlForms.AntiforgeryToken(page),
                ["_handler"] = "login"
            })
        };
        if (cultureCookie is not null)
        {
            request.Headers.TryAddWithoutValidation("Cookie", cultureCookie);
        }

        if (acceptLanguage is not null)
        {
            request.Headers.TryAddWithoutValidation("Accept-Language", acceptLanguage);
        }

        return await browser.SendAsync(request);
    }

    private static async Task<HttpResponseMessage> PostLanguageAsync(
        HttpClient browser, string pageToReadTokenFrom, string language, string returnUrl, bool withToken = true)
    {
        var token = withToken ? HtmlForms.AntiforgeryToken(await browser.GetStringAsync(pageToReadTokenFrom)) : "invalid";
        return await browser.PostAsync("/language", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["language"] = language,
            ["returnUrl"] = returnUrl,
            ["__RequestVerificationToken"] = token
        }));
    }

    // ---- Login screens ----

    [Fact]
    public async Task Login_ByDefault_IsInSpanish()
    {
        using var browser = _factory.CreateBrowser();

        var html = await GetHtmlAsync(browser, "/login");

        html.Should().Contain("<title>Iniciar sesión - SPC</title>").And.Contain(">Iniciar sesión</h1>")
            .And.Contain(">Usuario</label>").And.Contain(">Contraseña</label>").And.Contain(">Ingresar</button>");
    }

    [Fact]
    public async Task Login_WithEnglishBrowser_IsInEnglish()
    {
        using var browser = _factory.CreateBrowser();

        var html = await GetHtmlAsync(browser, "/login", "en-US,en;q=0.9");

        html.Should().Contain("<title>Sign in - SPC</title>").And.Contain(">Sign in</h1>")
            .And.Contain(">Username</label>").And.Contain(">Password</label>").And.Contain(">Sign in</button>")
            .And.NotContain("Iniciar sesión").And.NotContain("Ingresar");
    }

    [Theory]
    [InlineData("es-AR", "Ingrese el usuario", "Ingrese la contraseña")]
    [InlineData("en-US", "Enter the username", "Enter the password")]
    public async Task Login_EmptyForm_ShowsValidationMessagesInTheBrowserLanguage(string language, string userMessage, string passwordMessage)
    {
        using var browser = _factory.CreateBrowser();

        var response = await PostLoginAsync(browser, userName: "", password: "", acceptLanguage: language);

        var html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
        html.Should().Contain(userMessage).And.Contain(passwordMessage);
    }

    [Theory]
    [InlineData("/login/2fa", "Verificación en dos pasos", "Two-step verification")]
    [InlineData("/access-denied", "Acceso denegado", "Access denied")]
    public async Task AnonymousScreens_AreTranslated(string path, string spanish, string english)
    {
        _factory.Api.OnJson("POST", "/api/auth/login", new { requiresTwoFactor = true, twoFactorToken = "challenge-1" });
        using var browser = _factory.CreateBrowser();
        if (path == "/login/2fa")
        {
            // The 2FA page redirects to /login without a pending challenge, so open one first.
            await PostLoginAsync(browser);
        }

        (await GetHtmlAsync(browser, path, "es-AR")).Should().Contain(spanish).And.NotContain(english);
        (await GetHtmlAsync(browser, path, "en-US")).Should().Contain(english).And.NotContain(spanish);
    }

    // ---- Authenticated screens ----

    [Fact]
    public async Task Menu_AndTopBar_AreInSpanishForSpanishUsers()
    {
        using var browser = await SignedInBrowserAsync("es-AR");

        var html = await GetHtmlAsync(browser, "/not-found");

        html.Should().Contain("Inicio").And.Contain(">Ventas<").And.Contain(">Inventario<").And.Contain(">Cuenta<")
            .And.Contain("Clientes").And.Contain("Cuenta Corriente").And.Contain(">Usuarios<")
            .And.Contain(">Mi cuenta</a>").And.Contain(">Cerrar sesión</button>");
    }

    [Fact]
    public async Task Menu_AndTopBar_AreInEnglishForEnglishUsers()
    {
        using var browser = await SignedInBrowserAsync("en-US");

        var html = await GetHtmlAsync(browser, "/not-found", "es-AR");

        html.Should().Contain("Home").And.Contain(">Sales<").And.Contain(">Inventory<").And.Contain(">Account<")
            .And.Contain("Customers").And.Contain("Current account").And.Contain(">Users<")
            .And.Contain(">My account</a>").And.Contain(">Sign out</button>")
            .And.NotContain("Inicio").And.NotContain(">Ventas<").And.NotContain("Cerrar sesión").And.NotContain(">Mi cuenta</a>");
    }

    [Theory]
    [InlineData("es-AR", "<title>SPC - Sistema de Gestión</title>", "Sistema de Gestión Integral - ERP")]
    [InlineData("en-US", "<title>SPC - Management System</title>", "Integrated Management System - ERP")]
    public async Task Home_TitleAndSubtitle_AreSpelledInTheUsersLanguage(string language, string title, string subtitle)
    {
        using var browser = await SignedInBrowserAsync(language);

        var html = await GetHtmlAsync(browser, "/", language);

        html.Should().Contain(title).And.Contain(subtitle).And.NotContain("Gestion");
    }

    [Theory]
    [InlineData("es-AR", "Versión:")]
    [InlineData("en-US", "Version:")]
    public async Task Home_VersionLabel_IsSpelledInTheUsersLanguage(string language, string label)
    {
        using var browser = await SignedInBrowserAsync(language);

        var html = await GetHtmlAsync(browser, "/", language);

        html.Should().Contain(label);
    }

    [Theory]
    [InlineData("es-AR", "No encontrado", "Lo sentimos, el contenido que busca no existe.")]
    [InlineData("en-US", "Not Found", "Sorry, the content you are looking for does not exist.")]
    public async Task NotFoundPage_IsTranslated(string language, string title, string message)
    {
        using var browser = await SignedInBrowserAsync(language);

        var html = await GetHtmlAsync(browser, "/not-found");

        html.Should().Contain(title).And.Contain(message);
    }

    [Theory]
    [InlineData("es-AR", "Usuario:", "Nombre:", "Rol:", "Cambiar contraseña", "Verificación en dos pasos", "Desactivada")]
    [InlineData("en-US", "Username:", "Name:", "Role:", "Change password", "Two-step verification", "Disabled")]
    public async Task MyAccountPage_IsTranslated(string language, string userLabel, string nameLabel, string roleLabel,
        string changePassword, string twoFactor, string disabledBadge)
    {
        using var browser = await SignedInBrowserAsync(language);

        var html = await GetHtmlAsync(browser, "/account");

        html.Should().Contain(userLabel).And.Contain(nameLabel).And.Contain(roleLabel)
            .And.Contain(changePassword).And.Contain(twoFactor).And.Contain(disabledBadge);
    }

    [Fact]
    public async Task MyAccountLanguageHelp_DoesNotPromiseAnInstantChangeOnEveryDevice()
    {
        using var browser = await SignedInBrowserAsync("es-AR");

        var html = await GetHtmlAsync(browser, "/account");

        html.Should().NotContain("se usa en todos sus dispositivos");
        html.Should().Contain("otros dispositivos");
    }

    // ---- Language selector ----

    [Fact]
    public async Task LanguageSelector_IsOnTheLoginPage_OneButtonPerSupportedLanguage()
    {
        using var browser = _factory.CreateBrowser();

        var html = await GetHtmlAsync(browser, "/login");

        html.Should().Contain("id=\"language-selector\"").And.Contain("action=\"/language\"");
        foreach (var language in SupportedLanguages.All)
        {
            html.Should().Contain($"name=\"language\" value=\"{language}\"");
        }
    }

    [Theory]
    [InlineData("/account")]
    [InlineData("/not-found")]
    public async Task LanguageSelector_IsOnAuthenticatedPages(string path)
    {
        using var browser = await SignedInBrowserAsync("es-AR");

        var html = await GetHtmlAsync(browser, path);

        html.Should().Contain("id=\"language-selector\"");
        foreach (var language in SupportedLanguages.All)
        {
            html.Should().Contain($"name=\"language\" value=\"{language}\"");
        }
    }

    [Theory]
    [MemberData(nameof(Languages))]
    public async Task AcceptLanguage_ByLanguagePrefix_WorksForEverySupportedLanguage(string language)
    {
        using var browser = _factory.CreateBrowser();
        var prefix = language.Split('-')[0];

        LangOf(await GetHtmlAsync(browser, "/login", prefix)).Should().Be(language);
    }

    [Fact]
    public async Task MyAccountSelector_ListsEverySupportedLanguageByItsOwnName()
    {
        using var browser = await SignedInBrowserAsync("es-AR");

        var html = await GetHtmlAsync(browser, "/account");

        foreach (var language in SupportedLanguages.All)
        {
            html.Should().Contain($"<option value=\"{language}\"");
        }

        html.Should().Contain(">Español (Argentina)</option>").And.Contain(">English</option>");
    }

    [Fact]
    public async Task LanguageEndpoint_Anonymous_SetsOnlyTheCultureCookie()
    {
        using var browser = _factory.CreateBrowser();

        var response = await PostLanguageAsync(browser, "/login", "en-US", "/login");

        response.StatusCode.Should().Be(HttpStatusCode.Redirect);
        response.Headers.Location!.OriginalString.Should().Be("/login");
        SetCookies(response).Should().Contain(cookie => cookie.StartsWith(CultureCookieName + "=") && cookie.Contains("en-US"));
        _factory.Api.Requests.Should().BeEmpty();
        LangOf(await GetHtmlAsync(browser, "/login", "es-AR")).Should().Be("en-US");
    }

    [Fact]
    public async Task LanguageEndpoint_Authenticated_SavesThroughTheApiAndReloadsThroughTheLanguageFlow()
    {
        using var browser = await SignedInBrowserAsync(null);
        _factory.Api.On("PUT", "/api/auth/me/language", _ => new HttpResponseMessage(HttpStatusCode.NoContent));

        var response = await PostLanguageAsync(browser, "/account", "en-US", "/account");

        response.StatusCode.Should().Be(HttpStatusCode.Redirect);
        response.Headers.Location!.OriginalString.Should().Be("/account/language?returnUrl=%2Faccount");
        var save = _factory.Api.Requests.Single(request => request.Method == "PUT" && request.Path == "/api/auth/me/language");
        save.Body.Should().Contain("\"language\":\"en-US\"");
        save.Authorization.Should().Be("Bearer access-1");
    }

    [Fact]
    public async Task LanguageEndpoint_RejectsMissingAntiforgeryToken_UnsupportedLanguageAndExternalReturnUrl()
    {
        using var browser = _factory.CreateBrowser();

        // A 400 is re-executed as /not-found by the status code pages, which sends an anonymous user to the login page.
        var rejected = await PostLanguageAsync(browser, "/login", "en-US", "/login", withToken: false);
        rejected.StatusCode.Should().BeOneOf(HttpStatusCode.BadRequest, HttpStatusCode.Redirect);
        rejected.Headers.Location?.OriginalString.Should().NotBe("/login");
        SetCookies(rejected).Should().NotContain(cookie => cookie.StartsWith(CultureCookieName + "="));

        var unsupported = await PostLanguageAsync(browser, "/login", "fr-FR", "/login");
        unsupported.StatusCode.Should().Be(HttpStatusCode.Redirect);
        SetCookies(unsupported).Should().NotContain(cookie => cookie.StartsWith(CultureCookieName + "="));

        var external = await PostLanguageAsync(browser, "/login", "en-US", "https://evil.example/");
        external.Headers.Location!.OriginalString.Should().Be("/");
        _factory.Api.Requests.Should().BeEmpty();
    }

    // ---- Review advisories (L7) ----

    [Fact]
    public async Task Login_WithoutStoredPreference_DeletesAStaleCultureCookie()
    {
        _factory.Api.OnJson("POST", "/api/auth/login", StubApiHandler.Tokens("Admin", preferredLanguage: null));
        using var browser = _factory.CreateBrowser();

        var response = await PostLoginAsync(browser, cultureCookie: EnglishCultureCookie);

        response.StatusCode.Should().Be(HttpStatusCode.Redirect);
        SetCookies(response).Should().Contain(cookie =>
            cookie.StartsWith(CultureCookieName + "=;") && cookie.Contains("expires=Thu, 01 Jan 1970"));
    }

    [Fact]
    public async Task Login_WithoutStoredPreferenceAndWithoutCultureCookie_TouchesNoCultureCookie()
    {
        _factory.Api.OnJson("POST", "/api/auth/login", StubApiHandler.Tokens("Admin", preferredLanguage: null));
        using var browser = _factory.CreateBrowser();

        var response = await PostLoginAsync(browser);

        SetCookies(response).Should().NotContain(cookie => cookie.StartsWith(CultureCookieName + "="));
    }

    [Fact]
    public async Task Login_WithStoredPreference_WritesTheCultureCookie()
    {
        _factory.Api.OnJson("POST", "/api/auth/login", StubApiHandler.Tokens("Admin", preferredLanguage: "es-AR"));
        using var browser = _factory.CreateBrowser();

        var response = await PostLoginAsync(browser, cultureCookie: EnglishCultureCookie);

        SetCookies(response).Should().Contain(cookie => cookie.StartsWith(CultureCookieName + "=") && cookie.Contains("es-AR"));
    }

    [Fact]
    public async Task LanguageChangedOnAnotherDevice_IsPickedUpOnTheNextPageLoad()
    {
        using var factory = new SpcWebFrontendFactory(new() { ["Localization:LanguageRefreshSeconds"] = "0" });
        using var browser = await SignedInBrowserAsync(null, factory);
        LangOf(await GetHtmlAsync(browser, "/not-found", "es-AR")).Should().Be("es-AR");
        // The same user picks English on another device.
        StubCurrentUser(factory.Api, "en-US");

        using var request = new HttpRequestMessage(HttpMethod.Get, "/not-found");
        request.Headers.TryAddWithoutValidation("Accept-Language", "es-AR");
        using var response = await browser.SendAsync(request);

        LangOf(await response.Content.ReadAsStringAsync()).Should().Be("en-US");
        SetCookies(response).Should().Contain(cookie => cookie.StartsWith(CultureCookieName + "=") && cookie.Contains("en-US"));
        LangOf(await GetHtmlAsync(browser, "/not-found", "es-AR")).Should().Be("en-US");
    }

    [Fact]
    public async Task LanguageClearedOnAnotherDevice_FallsBackToTheBrowserLanguage()
    {
        using var factory = new SpcWebFrontendFactory(new() { ["Localization:LanguageRefreshSeconds"] = "0" });
        using var browser = await SignedInBrowserAsync("en-US", factory);
        StubCurrentUser(factory.Api, null);

        // The culture cookie of the earlier choice still travels with this request and is deleted by its response.
        using var request = new HttpRequestMessage(HttpMethod.Get, "/not-found");
        request.Headers.TryAddWithoutValidation("Accept-Language", "es-AR");
        using var response = await browser.SendAsync(request);

        SetCookies(response).Should().Contain(cookie => cookie.StartsWith(CultureCookieName + "=;"));
        LangOf(await GetHtmlAsync(browser, "/not-found", "es-AR")).Should().Be("es-AR");
    }

    [Fact]
    public async Task LanguageCheck_WhenTheApiIsUnreachable_StillServesThePage()
    {
        // Review advisory R3-refresh-api-failure-throws: the language check is best effort.
        using var factory = new SpcWebFrontendFactory(new() { ["Localization:LanguageRefreshSeconds"] = "0" });
        using var browser = await SignedInBrowserAsync("en-US", factory);
        factory.Api.On("GET", "/api/auth/me", _ => throw new HttpRequestException("API unreachable"));

        using var request = new HttpRequestMessage(HttpMethod.Get, "/not-found");
        request.Headers.TryAddWithoutValidation("Accept-Language", "es-AR");
        using var response = await browser.SendAsync(request);

        response.StatusCode.Should().NotBe(HttpStatusCode.InternalServerError);
        LangOf(await response.Content.ReadAsStringAsync()).Should().Be("en-US");
    }

    [Fact]
    public async Task LanguageCheck_IsThrottled_SoPageLoadsDoNotCallTheApiEveryTime()
    {
        using var browser = await SignedInBrowserAsync("es-AR");

        await GetHtmlAsync(browser, "/not-found");
        await GetHtmlAsync(browser, "/not-found");

        _factory.Api.Requests.Should().NotContain(request => request.Path == "/api/auth/me");
    }
}
