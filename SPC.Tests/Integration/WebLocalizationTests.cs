using System.Net;
using System.Text.RegularExpressions;
using FluentAssertions;
using SPC.Tests.Infrastructure;

namespace SPC.Tests.Integration;

/// <summary>
/// Web request localization (i18n S1, S2): stored preference, then culture cookie, then Accept-Language, then es-AR.
/// The page language is observed through the lang attribute of the html element and the "Mi cuenta" selector.
/// </summary>
public sealed partial class WebLocalizationTests : IDisposable
{
    private readonly SpcWebFrontendFactory _factory = new();

    public void Dispose() => _factory.Dispose();

    [GeneratedRegex("<html[^>]*lang=\"(?<lang>[^\"]+)\"")]
    private static partial Regex HtmlLang();

    private static string LangOf(string html) => HtmlLang().Match(html).Groups["lang"].Value;

    private static async Task<string> GetAsync(HttpClient browser, string path, string? acceptLanguage = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        if (acceptLanguage is not null)
        {
            request.Headers.TryAddWithoutValidation("Accept-Language", acceptLanguage);
        }

        using var response = await browser.SendAsync(request);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return await response.Content.ReadAsStringAsync();
    }

    private async Task<HttpClient> SignedInBrowserAsync(string? preferredLanguage)
    {
        _factory.Api.OnJson("POST", "/api/auth/login", StubApiHandler.Tokens("Admin", preferredLanguage: preferredLanguage));
        _factory.Api.OnJson("GET", "/api/auth/me", new
        {
            id = "user-1", userName = "ana", displayName = "Ana Pérez", roles = new[] { "Admin" },
            mustChangePassword = false, twoFactorEnabled = false, preferredLanguage
        });
        var browser = _factory.CreateBrowser();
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

    [Fact]
    public async Task NoPreferenceAndNoBrowserLanguage_UsesSpanishArgentina()
    {
        using var browser = _factory.CreateBrowser();

        LangOf(await GetAsync(browser, "/login")).Should().Be("es-AR");
    }

    [Theory]
    [InlineData("en-US", "en-US")]
    [InlineData("en-US,en;q=0.9,es;q=0.8", "en-US")]
    [InlineData("en-GB,en;q=0.9", "en-US")]
    [InlineData("es-ES,es;q=0.9,en;q=0.8", "es-AR")]
    [InlineData("fr-FR,fr;q=0.9", "es-AR")]
    [InlineData("fr-FR,fr;q=0.9,en;q=0.5", "en-US")]
    [InlineData("zz-garbage;;q=", "es-AR")]
    public async Task BrowserLanguage_DecidesWhenThereIsNoPreference(string acceptLanguage, string expected)
    {
        using var browser = _factory.CreateBrowser();

        LangOf(await GetAsync(browser, "/login", acceptLanguage)).Should().Be(expected);
    }

    [Fact]
    public async Task CultureCookie_BeatsBrowserLanguage()
    {
        using var browser = _factory.CreateBrowser();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/login");
        request.Headers.TryAddWithoutValidation("Accept-Language", "es-AR");
        request.Headers.TryAddWithoutValidation("Cookie", ".AspNetCore.Culture=c%3Den-US%7Cuic%3Den-US");

        var html = await (await browser.SendAsync(request)).Content.ReadAsStringAsync();

        LangOf(html).Should().Be("en-US");
    }

    [Theory]
    [InlineData("en-US", "es-AR", "en-US")]
    [InlineData("es-AR", "en-US", "es-AR")]
    public async Task StoredPreference_BeatsBrowserLanguage(string stored, string browserLanguage, string expected)
    {
        using var browser = await SignedInBrowserAsync(stored);

        LangOf(await GetAsync(browser, "/account", browserLanguage)).Should().Be(expected);
    }

    [Fact]
    public async Task StoredPreference_BeatsCultureCookie()
    {
        using var browser = await SignedInBrowserAsync("es-AR");
        using var request = new HttpRequestMessage(HttpMethod.Get, "/account");
        request.Headers.TryAddWithoutValidation("Cookie", ".AspNetCore.Culture=c%3Den-US%7Cuic%3Den-US");

        // HandleCookies merges the jar with this header; the stored preference must still win.
        var html = await (await browser.SendAsync(request)).Content.ReadAsStringAsync();

        LangOf(html).Should().Be("es-AR");
    }

    [Fact]
    public async Task SignedInWithoutPreference_FollowsBrowserLanguage()
    {
        using var browser = await SignedInBrowserAsync(null);

        LangOf(await GetAsync(browser, "/account", "en-US")).Should().Be("en-US");
    }

    [Theory]
    [InlineData("es-AR", "Idioma", "Español (Argentina)")]
    [InlineData("en-US", "Language", "English")]
    public async Task MyAccountPage_RendersLanguageSelectorInTheUserLanguage(string language, string label, string selectedOption)
    {
        using var browser = await SignedInBrowserAsync(language);

        var html = WebUtility.HtmlDecode(await GetAsync(browser, "/account"));

        html.Should().Contain("id=\"language-select\"");
        html.Should().Contain(label);
        html.Should().Contain("Español (Argentina)").And.Contain("English");
        html.Should().Contain(selectedOption);
    }

    [Fact]
    public async Task SetLanguageEndpoint_RefreshesClaimFromApiAndSetsCultureCookie()
    {
        using var browser = await SignedInBrowserAsync(null);
        // The user picks English in "Mi cuenta": the API now stores it and /me reports it.
        _factory.Api.OnJson("GET", "/api/auth/me", new
        {
            id = "user-1", userName = "ana", displayName = "Ana Pérez", roles = new[] { "Admin" },
            mustChangePassword = false, twoFactorEnabled = false, preferredLanguage = "en-US"
        });

        var response = await browser.GetAsync("/account/language?returnUrl=%2Faccount");

        response.StatusCode.Should().Be(HttpStatusCode.Redirect);
        response.Headers.Location!.OriginalString.Should().Be("/account");
        response.Headers.GetValues("Set-Cookie").Should().Contain(c => c.StartsWith(".AspNetCore.Culture="));
        LangOf(await GetAsync(browser, "/account", "es-AR")).Should().Be("en-US");
    }

    [Fact]
    public async Task SetLanguageEndpoint_Anonymous_RedirectsToLogin()
    {
        using var browser = _factory.CreateBrowser();

        var response = await browser.GetAsync("/account/language?returnUrl=%2Faccount");

        response.StatusCode.Should().Be(HttpStatusCode.Redirect);
        response.Headers.Location!.OriginalString.Should().Contain("/login");
    }

    [Fact]
    public async Task SetLanguageEndpoint_IgnoresExternalReturnUrl()
    {
        using var browser = await SignedInBrowserAsync("en-US");

        var response = await browser.GetAsync("/account/language?returnUrl=https%3A%2F%2Fevil.example%2F");

        response.StatusCode.Should().Be(HttpStatusCode.Redirect);
        response.Headers.Location!.OriginalString.Should().NotContain("evil.example");
    }
}
