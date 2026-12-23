extern alias SPCWEB;

using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using SPC.Shared.Security;
using SPC.Tests.Infrastructure;
using SharedResource = SPCWEB::SPC.Web.SharedResource;
using ApiErrorTexts = SPCWEB::SPC.Web.Localization.ApiErrorTexts;
using ApiError = SPCWEB::SPC.Web.Services.Auth.ApiError;
using ApiErrorItem = SPCWEB::SPC.Web.Services.Auth.ApiErrorItem;

namespace SPC.Tests.Integration;

/// <summary>
/// The Web translates API errors by <c>code</c> through the localizer and falls back to the API <c>error</c> text
/// (i18n S1, S2), plus the T2 review advisories and browser findings (L9): language save failure notice, selector
/// return URL on error pages, language picked on the login page, and the Home date.
/// </summary>
public sealed partial class WebApiErrorTranslationTests : IDisposable
{
    private const string CultureCookieName = ".AspNetCore.Culture";
    private const string PickedLanguageCookieName = "spc_lang_pick";
    private const string EnglishCultureCookie = CultureCookieName + "=c%3Den-US%7Cuic%3Den-US";

    private readonly SpcWebFrontendFactory _factory = new();
    private readonly List<IDisposable> _disposables = [];

    public void Dispose()
    {
        _disposables.ForEach(disposable => disposable.Dispose());
        _factory.Dispose();
    }

    [GeneratedRegex("name=\"returnUrl\" value=\"(?<url>[^\"]*)\"")]
    private static partial Regex ReturnUrlInput();

    private static IEnumerable<string> SetCookies(HttpResponseMessage response) =>
        response.Headers.TryGetValues("Set-Cookie", out var values) ? values : [];

    private static async Task<HttpResponseMessage> PostFormAsync(
        HttpClient browser, string path, string pageToReadTokenFrom, string handler, Dictionary<string, string> fields,
        string? acceptLanguage = null, string? cookie = null)
    {
        var page = await browser.GetStringAsync(pageToReadTokenFrom);
        fields["__RequestVerificationToken"] = HtmlForms.AntiforgeryToken(page);
        fields["_handler"] = handler;
        using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = new FormUrlEncodedContent(fields) };
        if (acceptLanguage is not null)
        {
            request.Headers.TryAddWithoutValidation("Accept-Language", acceptLanguage);
        }

        if (cookie is not null)
        {
            request.Headers.TryAddWithoutValidation("Cookie", cookie);
        }

        return await browser.SendAsync(request);
    }

    private static Task<HttpResponseMessage> PostLoginAsync(HttpClient browser, string? acceptLanguage = null, string? cookie = null) =>
        PostFormAsync(browser, "/login", "/login", "login",
            new() { ["Input.UserName"] = "ana", ["Input.Password"] = "Secreta12345" }, acceptLanguage, cookie);

    private static async Task<string> HtmlOf(HttpResponseMessage response) =>
        WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());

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

    private async Task<HttpClient> SignedInBrowserAsync(string? preferredLanguage = null, bool mustChangePassword = false)
    {
        _factory.Api.OnJson("POST", "/api/auth/login",
            StubApiHandler.Tokens("Admin", mustChangePassword, preferredLanguage: preferredLanguage));
        var browser = _factory.CreateBrowser();
        _disposables.Add(browser);
        (await PostLoginAsync(browser)).StatusCode.Should().Be(HttpStatusCode.Redirect);
        return browser;
    }

    // ---- Translation by code ----

    [Theory]
    [InlineData("es-AR", "Usuario o contraseña incorrectos")]
    [InlineData("en-US", "Incorrect username or password")]
    public async Task LoginFailure_IsTranslatedByCode(string language, string expected)
    {
        _factory.Api.OnJson("POST", "/api/auth/login",
            new { error = "Usuario o contraseña incorrectos", code = AuthErrorCodes.InvalidCredentials }, HttpStatusCode.Unauthorized);
        using var browser = _factory.CreateBrowser();

        var html = await HtmlOf(await PostLoginAsync(browser, language));

        html.Should().Contain($"role=\"alert\">{expected}</div>");
        if (language == "en-US")
        {
            html.Should().NotContain("Usuario o contraseña incorrectos");
        }
    }

    [Fact]
    public async Task LoginFailure_WithUnknownCode_ShowsTheApiText()
    {
        _factory.Api.OnJson("POST", "/api/auth/login",
            new { error = "Texto original de la API", code = "auth.brand_new_code" }, HttpStatusCode.Unauthorized);
        using var browser = _factory.CreateBrowser();

        var html = await HtmlOf(await PostLoginAsync(browser, "en-US"));

        html.Should().Contain("Texto original de la API");
    }

    [Fact]
    public async Task LoginFailure_WithoutCode_ShowsTheApiText()
    {
        _factory.Api.OnJson("POST", "/api/auth/login", new { error = "Texto sin código" }, HttpStatusCode.Unauthorized);
        using var browser = _factory.CreateBrowser();

        (await HtmlOf(await PostLoginAsync(browser, "en-US"))).Should().Contain("Texto sin código");
    }

    [Theory]
    [InlineData("es-AR", "Cuenta bloqueada temporalmente. Intente más tarde.")]
    [InlineData("en-US", "Account temporarily locked. Try again later.")]
    public async Task LockedOut_IsTranslated(string language, string expected)
    {
        _factory.Api.OnJson("POST", "/api/auth/login",
            new { error = "Cuenta bloqueada temporalmente. Intente más tarde.", code = AuthErrorCodes.LockedOut }, HttpStatusCode.Unauthorized);
        using var browser = _factory.CreateBrowser();

        (await HtmlOf(await PostLoginAsync(browser, language))).Should().Contain(expected);
    }

    [Theory]
    [InlineData("es-AR", "Demasiados intentos. Espere un minuto y vuelva a intentar.")]
    [InlineData("en-US", "Too many attempts. Wait a minute and try again.")]
    public async Task RateLimited_IsTranslated(string language, string expected)
    {
        _factory.Api.On("POST", "/api/auth/login", _ => new HttpResponseMessage(HttpStatusCode.TooManyRequests));
        using var browser = _factory.CreateBrowser();

        (await HtmlOf(await PostLoginAsync(browser, language))).Should().Contain(expected);
    }

    [Theory]
    [InlineData("es-AR", "No se pudo conectar con el servidor. Intente nuevamente.")]
    [InlineData("en-US", "Could not reach the server. Try again.")]
    public async Task ApiUnavailable_IsTranslated(string language, string expected)
    {
        _factory.Api.On("POST", "/api/auth/login", _ => throw new HttpRequestException("down"));
        using var browser = _factory.CreateBrowser();

        (await HtmlOf(await PostLoginAsync(browser, language))).Should().Contain(expected);
    }

    [Theory]
    [InlineData("es-AR", "La contraseña debe tener al menos 12 caracteres.", "No se pudo cambiar la contraseña.")]
    [InlineData("en-US", "The password must be at least 12 characters long.", "Could not change the password.")]
    public async Task ChangePassword_ParameterizedErrors_RenderTheValueInBothLanguages(string language, string tooShort, string headline)
    {
        _factory.Api.OnJson("POST", "/api/auth/change-password", new
        {
            error = "No se pudo cambiar la contraseña.",
            errors = new[] { "La contraseña debe tener al menos 12 caracteres.", "La contraseña debe contener al menos un número." },
            code = AuthErrorCodes.PasswordChangeFailed,
            codes = new[] { AuthErrorCodes.PasswordTooShort, AuthErrorCodes.PasswordRequiresDigit },
            parameters = new int?[] { 12, null }
        }, HttpStatusCode.BadRequest);
        using var browser = await SignedInBrowserAsync(mustChangePassword: true);

        var response = await PostFormAsync(browser, "/account/change-password", "/account/change-password", "change-password",
            new() { ["Input.CurrentPassword"] = "Inicial12345", ["Input.NewPassword"] = "corta", ["Input.ConfirmPassword"] = "corta" },
            language);

        var html = await HtmlOf(response);
        html.Should().Contain(headline).And.Contain($"<li>{tooShort}</li>");
        if (language == "en-US")
        {
            html.Should().Contain("<li>The password must contain at least one digit.</li>").And.NotContain("La contraseña debe");
        }
    }

    [Fact]
    public async Task ChangePassword_WithoutCodes_ShowsTheApiTextsAsBefore()
    {
        _factory.Api.OnJson("POST", "/api/auth/change-password",
            new { error = "No se pudo cambiar la contraseña", errors = new[] { "Texto A", "Texto B" } }, HttpStatusCode.BadRequest);
        using var browser = await SignedInBrowserAsync(mustChangePassword: true);

        var response = await PostFormAsync(browser, "/account/change-password", "/account/change-password", "change-password",
            new() { ["Input.CurrentPassword"] = "Inicial12345", ["Input.NewPassword"] = "corta", ["Input.ConfirmPassword"] = "corta" },
            "en-US");

        (await HtmlOf(response)).Should().Contain("No se pudo cambiar la contraseña").And.Contain("<li>Texto A</li>").And.Contain("<li>Texto B</li>");
    }

    // ---- Localizer by code (also used by the interactive account and users pages) ----

    private IStringLocalizer<SharedResource> Localizer => _factory.Services.GetRequiredService<IStringLocalizer<SharedResource>>();

    private static string InCulture(string language, Func<string> action)
    {
        var previous = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(language);
            return action();
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    public static TheoryData<string, string, string> UsersAndAccountMessages() => new()
    {
        { AuthErrorCodes.UserNotFound, "Usuario no encontrado", "User not found" },
        { AuthErrorCodes.LastActiveAdmin, "Debe quedar al menos un administrador activo", "At least one active administrator must remain" },
        { AuthErrorCodes.CannotDisableSelf, "No puede desactivar su propio usuario", "You cannot deactivate your own user" },
        { AuthErrorCodes.DuplicateUserName, "El usuario ya existe", "The user already exists" },
        { AuthErrorCodes.InvalidTwoFactorCode, "Código de verificación incorrecto.", "Incorrect verification code." },
        { AuthErrorCodes.LanguageUnsupported, "Idioma no soportado. Use es-AR o en-US.", "Unsupported language. Use es-AR or en-US." }
    };

    [Theory]
    [MemberData(nameof(UsersAndAccountMessages))]
    public void ApiErrorTexts_TranslatesByCode_SpanishIsTheApiText(string code, string spanish, string english)
    {
        var error = new ApiError("Texto de la API", code, []);

        InCulture("es-AR", () => ApiErrorTexts.Message(Localizer, error, null)).Should().Be(spanish);
        InCulture("en-US", () => ApiErrorTexts.Message(Localizer, error, null)).Should().Be(english);
    }

    [Fact]
    public void ApiErrorTexts_ParameterizedItems_UseTheParameter()
    {
        var error = new ApiError("La contraseña no cumple la política", AuthErrorCodes.PasswordPolicy,
        [
            new ApiErrorItem("La contraseña debe tener al menos 14 caracteres.", AuthErrorCodes.PasswordTooShort, 14),
            new ApiErrorItem("La contraseña debe tener al menos 3 caracteres distintos.", AuthErrorCodes.PasswordRequiresUniqueChars, 3)
        ]);

        InCulture("en-US", () => ApiErrorTexts.Message(Localizer, error, null)).Should().Be(
            "The password does not meet the policy: The password must be at least 14 characters long. " +
            "The password must have at least 3 distinct characters.");
        InCulture("es-AR", () => ApiErrorTexts.Message(Localizer, error, null)).Should().Be(
            "La contraseña no cumple la política: La contraseña debe tener al menos 14 caracteres. " +
            "La contraseña debe tener al menos 3 caracteres distintos.");
    }

    [Fact]
    public void ApiErrorTexts_UnknownOrMissingCode_FallsBackToTheApiText()
    {
        InCulture("en-US", () => ApiErrorTexts.Message(Localizer, new ApiError("Texto", "users.future_code", []), "otro"))
            .Should().Be("Texto");
        InCulture("en-US", () => ApiErrorTexts.Message(Localizer, new ApiError("Texto", null, [new ApiErrorItem("Item", "x.y", null)]), null))
            .Should().Be("Texto: Item");
        InCulture("en-US", () => ApiErrorTexts.Message(Localizer, null, "Solo texto")).Should().Be("Solo texto");
    }

    [Fact]
    public void ApiErrorTexts_NothingKnown_ShowsTheLocalizedUnexpectedMessage()
    {
        InCulture("en-US", () => ApiErrorTexts.Message(Localizer, null, null)).Should().Be("The operation could not be completed. Try again.");
        InCulture("es-AR", () => ApiErrorTexts.Message(Localizer, null, null)).Should().Be("No se pudo completar la operación. Intente nuevamente.");
    }

    // ---- Language picked after a failed save (R3-language-post-save-failure-silent) ----

    private static async Task<HttpResponseMessage> PostLanguageAsync(HttpClient browser, string pageToReadTokenFrom, string language, string returnUrl) =>
        await PostFormAsync(browser, "/language", pageToReadTokenFrom, "x",
            new() { ["language"] = language, ["returnUrl"] = returnUrl });

    [Fact]
    public async Task LanguageSelector_WhenTheApiSaveFails_ShowsALocalizedNoticeOnTheReturnedPage()
    {
        using var browser = await SignedInBrowserAsync("es-AR");
        _factory.Api.OnJson("PUT", "/api/auth/me/language", new { error = "Idioma no soportado.", code = AuthErrorCodes.LanguageUnsupported },
            HttpStatusCode.BadRequest);

        var response = await PostLanguageAsync(browser, "/account", "en-US", "/account");

        response.StatusCode.Should().Be(HttpStatusCode.Redirect);
        var location = response.Headers.Location!.OriginalString;
        location.Should().StartWith("/account?").And.Contain("languageSaveFailed=1");
        var spanish = await GetHtmlAsync(browser, location, "en-US");
        spanish.Should().Contain("No se pudo guardar el idioma. Intente nuevamente.").And.Contain("role=\"alert\"");
        // The flag is not carried into the next language change.
        ReturnUrlInput().Match(spanish).Groups["url"].Value.Should().Be("/account");
    }

    [Fact]
    public async Task LanguageSelector_WhenTheApiSaveFails_ForAnEnglishUser_ShowsTheNoticeInEnglish()
    {
        using var browser = await SignedInBrowserAsync("en-US");
        _factory.Api.OnJson("PUT", "/api/auth/me/language", new { error = "x" }, HttpStatusCode.InternalServerError);

        var response = await PostLanguageAsync(browser, "/account", "es-AR", "/account?tab=1");

        var location = response.Headers.Location!.OriginalString;
        location.Should().StartWith("/account?tab=1&").And.Contain("languageSaveFailed=1");
        (await GetHtmlAsync(browser, location)).Should().Contain("Could not save the language. Try again.");
    }

    [Fact]
    public async Task LanguageSelector_WhenTheSaveWorks_ShowsNoNotice()
    {
        using var browser = await SignedInBrowserAsync("es-AR");
        _factory.Api.On("PUT", "/api/auth/me/language", _ => new HttpResponseMessage(HttpStatusCode.NoContent));

        var response = await PostLanguageAsync(browser, "/account", "en-US", "/account");

        response.Headers.Location!.OriginalString.Should().StartWith("/account/language?");
        (await GetHtmlAsync(browser, "/account")).Should().NotContain("No se pudo guardar el idioma");
    }

    [Fact]
    public async Task LanguageSelector_NoticeFlagOnAnAnonymousRequest_IsIgnoredByTheAnonymousFlow()
    {
        using var browser = _factory.CreateBrowser();

        var response = await PostLanguageAsync(browser, "/login", "en-US", "/login");

        response.Headers.Location!.OriginalString.Should().Be("/login");
    }

    // ---- Selector return URL on error pages (R3-selector-returnurl-querystring) ----

    [Theory]
    [InlineData("/no/such/page?x=1&y=2", "/no/such/page?x=1&amp;y=2")]
    [InlineData("/no/such/page", "/no/such/page")]
    [InlineData("/not-found", "/not-found")]
    public async Task LanguageSelector_ReturnUrl_IsThePageTheUserSees_NotTheReExecutedErrorPath(string path, string expectedReturnUrl)
    {
        using var browser = await SignedInBrowserAsync("es-AR");
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        using var response = await browser.SendAsync(request);

        var html = await response.Content.ReadAsStringAsync();

        html.Should().Contain("Lo sentimos, el contenido que busca no existe.");
        ReturnUrlInput().Match(html).Groups["url"].Value.Should().Be(expectedReturnUrl);
    }

    [Fact]
    public async Task LanguageSelector_ReturnUrl_OnARegularPage_KeepsThePathAndQuery()
    {
        using var browser = await SignedInBrowserAsync("es-AR");

        var html = WebUtility.HtmlDecode(await browser.GetStringAsync("/account?tab=2"));

        ReturnUrlInput().Match(html).Groups["url"].Value.Should().Be("/account?tab=2");
    }

    // ---- Language picked on the login page ----

    [Fact]
    public async Task AnonymousLanguagePick_SetsAShortLivedMarkerCookie()
    {
        using var browser = _factory.CreateBrowser();

        var response = await PostLanguageAsync(browser, "/login", "en-US", "/login");

        SetCookies(response).Should().Contain(cookie =>
            cookie.StartsWith(PickedLanguageCookieName + "=en-US") && cookie.Contains("httponly", StringComparison.OrdinalIgnoreCase)
            && cookie.Contains("max-age=", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Login_AfterPickingALanguageOnTheLoginPage_SavesItAsThePreference_WhenTheUserHasNone()
    {
        _factory.Api.OnJson("POST", "/api/auth/login", StubApiHandler.Tokens("Admin", preferredLanguage: null));
        _factory.Api.On("PUT", "/api/auth/me/language", _ => new HttpResponseMessage(HttpStatusCode.NoContent));
        using var browser = _factory.CreateBrowser();
        await PostLanguageAsync(browser, "/login", "en-US", "/login");

        var response = await PostLoginAsync(browser);

        response.StatusCode.Should().Be(HttpStatusCode.Redirect);
        var save = _factory.Api.Requests.Single(request => request.Method == "PUT" && request.Path == "/api/auth/me/language");
        save.Body.Should().Contain("\"language\":\"en-US\"");
        save.Authorization.Should().Be("Bearer access-1");
        SetCookies(response).Should().Contain(cookie => cookie.StartsWith(CultureCookieName + "=") && cookie.Contains("en-US"));
        SetCookies(response).Should().Contain(cookie =>
            cookie.StartsWith(PickedLanguageCookieName + "=;") && cookie.Contains("expires=Thu, 01 Jan 1970"));
        (await GetHtmlAsync(browser, "/no/such/page", "es-AR")).Should().Contain("lang=\"en-US\"");
    }

    [Fact]
    public async Task Login_AfterPickingALanguage_WhenTheSaveFails_KeepsTheChoiceForThisBrowser()
    {
        _factory.Api.OnJson("POST", "/api/auth/login", StubApiHandler.Tokens("Admin", preferredLanguage: null));
        _factory.Api.OnJson("PUT", "/api/auth/me/language", new { error = "x" }, HttpStatusCode.InternalServerError);
        using var browser = _factory.CreateBrowser();
        await PostLanguageAsync(browser, "/login", "en-US", "/login");

        var response = await PostLoginAsync(browser);

        response.StatusCode.Should().Be(HttpStatusCode.Redirect);
        SetCookies(response).Should().NotContain(cookie => cookie.StartsWith(CultureCookieName + "=;"));
    }

    [Fact]
    public async Task Login_WithAStoredPreference_IgnoresThePickedLanguage()
    {
        _factory.Api.OnJson("POST", "/api/auth/login", StubApiHandler.Tokens("Admin", preferredLanguage: "es-AR"));
        using var browser = _factory.CreateBrowser();
        await PostLanguageAsync(browser, "/login", "en-US", "/login");

        var response = await PostLoginAsync(browser);

        _factory.Api.Requests.Should().NotContain(request => request.Method == "PUT");
        SetCookies(response).Should().Contain(cookie => cookie.StartsWith(CultureCookieName + "=") && cookie.Contains("es-AR"));
    }

    [Fact]
    public async Task Login_WithACultureCookieThatWasNotPickedInThisSession_StillClearsIt_AndSavesNothing()
    {
        _factory.Api.OnJson("POST", "/api/auth/login", StubApiHandler.Tokens("Admin", preferredLanguage: null));
        using var browser = _factory.CreateBrowser();

        var response = await PostLoginAsync(browser, cookie: EnglishCultureCookie);

        _factory.Api.Requests.Should().NotContain(request => request.Method == "PUT");
        SetCookies(response).Should().Contain(cookie =>
            cookie.StartsWith(CultureCookieName + "=;") && cookie.Contains("expires=Thu, 01 Jan 1970"));
    }

    [Fact]
    public async Task Login_WithAnInvalidPickedLanguageMarker_IsTreatedAsStale()
    {
        _factory.Api.OnJson("POST", "/api/auth/login", StubApiHandler.Tokens("Admin", preferredLanguage: null));
        using var browser = _factory.CreateBrowser();

        var response = await PostLoginAsync(browser, cookie: EnglishCultureCookie + "; " + PickedLanguageCookieName + "=fr-FR");

        _factory.Api.Requests.Should().NotContain(request => request.Method == "PUT");
        SetCookies(response).Should().Contain(cookie => cookie.StartsWith(CultureCookieName + "=;"));
    }

    // ---- Home date ----

    private static string Normalize(string text) => text.Replace("\u00A0", " ").Replace("\u202F", " ");

    [Theory]
    [InlineData("es-AR")]
    [InlineData("en-US")]
    public async Task Home_Date_FollowsTheCulture(string language)
    {
        _factory.Api.OnJson("GET", "/api/clientes", Array.Empty<object>());
        using var browser = await SignedInBrowserAsync(language);
        var culture = CultureInfo.GetCultureInfo(language);

        var before = DateTime.Now;
        var html = Normalize(await GetHtmlAsync(browser, "/"));
        var after = DateTime.Now;

        var accepted = new[] { before, after }.Select(moment => moment.ToString("g", culture)).Distinct().ToList();
        accepted.Should().Contain(text => html.Contains(text), "the Home date uses the culture's short date and time");
    }

    [Fact]
    public async Task Home_Date_DiffersBetweenLanguages()
    {
        using var spanish = await SignedInBrowserAsync("es-AR");
        var spanishHtml = Normalize(await GetHtmlAsync(spanish, "/"));
        using var english = await SignedInBrowserAsync("en-US");
        var englishHtml = Normalize(await GetHtmlAsync(english, "/"));

        var spanishDate = Regex.Match(spanishHtml, "Fecha: <span class=\"text-muted\">(?<date>[^<]+)</span>").Groups["date"].Value;
        var englishDate = Regex.Match(englishHtml, "Date: <span class=\"text-muted\">(?<date>[^<]+)</span>").Groups["date"].Value;

        spanishDate.Should().NotBeNullOrEmpty();
        englishDate.Should().NotBeNullOrEmpty();
        englishDate.Should().MatchRegex(@"^\d{1,2}/\d{1,2}/\d{4},? \d{1,2}:\d{2} (AM|PM)$");
        spanishDate.Should().NotMatch(@"(AM|PM)$").And.MatchRegex(@"^\d{1,2}/\d{1,2}/\d{4},? \d{1,2}:\d{2}");
    }
}
