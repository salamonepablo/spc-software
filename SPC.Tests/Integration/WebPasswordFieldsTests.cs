using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using FluentAssertions;
using SPC.Shared.Security;
using SPC.Tests.Infrastructure;

namespace SPC.Tests.Integration;

/// <summary>
/// Password fields (i18n S7): show/hide eye on every password input, strength meter on new-password inputs and
/// match feedback on the repeat field. The behavior lives in one static script (wwwroot/js/password-fields.js) driven
/// by data attributes; these tests pin the rendered markup, the localized texts and the CSP-friendly wiring.
/// </summary>
public sealed partial class WebPasswordFieldsTests : IDisposable
{
    private readonly SpcWebFrontendFactory _factory = new();

    public void Dispose() => _factory.Dispose();

    public static TheoryData<string, string, string> ToggleTexts() => new()
    {
        { "es-AR", "Mostrar contraseña", "Ocultar contraseña" },
        { "en-US", "Show password", "Hide password" }
    };

    private static string RepositoryFile(params string[] parts) =>
        Path.GetFullPath(Path.Combine([AppContext.BaseDirectory, "..", "..", "..", "..", .. parts]));

    private static async Task<string> GetHtmlAsync(HttpClient browser, string path, string language)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.TryAddWithoutValidation("Accept-Language", language);
        using var response = await browser.SendAsync(request);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
    }

    private async Task<HttpClient> BrowserOnChangePasswordAsync()
    {
        _factory.Api.OnJson("POST", "/api/auth/login", StubApiHandler.Tokens(Roles.Admin, mustChangePassword: true));
        var browser = _factory.CreateBrowser();
        var page = await browser.GetStringAsync("/login");
        var response = await browser.PostAsync("/login", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Input.UserName"] = "ana",
            ["Input.Password"] = "Inicial12345",
            ["__RequestVerificationToken"] = HtmlForms.AntiforgeryToken(page),
            ["_handler"] = "login"
        }));
        response.StatusCode.Should().Be(HttpStatusCode.Redirect);
        return browser;
    }

    /// <summary>The opening tag of the element carrying the given attribute (and value), or empty.</summary>
    private static string TagWith(string html, string attribute, string value) =>
        Regex.Match(html, $"<[a-z]+[^>]*\\b{Regex.Escape(attribute)}=\"{Regex.Escape(value)}\"[^>]*>").Value;

    private static string Attribute(string tag, string name) =>
        Regex.Match(tag, $"\\b{Regex.Escape(name)}=\"(?<v>[^\"]*)\"").Groups["v"].Value;

    // ---- Eye toggle ----

    [Theory]
    [MemberData(nameof(ToggleTexts))]
    public async Task Login_PasswordInput_HasLocalizedToggleButton(string language, string show, string hide)
    {
        using var browser = _factory.CreateBrowser();

        var html = await GetHtmlAsync(browser, "/login", language);

        var toggle = TagWith(html, "data-password-toggle", "#login-password");
        toggle.Should().StartWith("<button").And.Contain("type=\"button\"");
        Attribute(toggle, "aria-label").Should().Be(show);
        Attribute(toggle, "title").Should().Be(show);
        Attribute(toggle, "aria-pressed").Should().Be("false");
        Attribute(toggle, "data-show-label").Should().Be(show);
        Attribute(toggle, "data-hide-label").Should().Be(hide);
    }

    [Fact]
    public async Task Login_PasswordInput_HasNoStrengthMeterNorMatchWiring()
    {
        using var browser = _factory.CreateBrowser();

        var html = await GetHtmlAsync(browser, "/login", "es-AR");

        html.Should().NotContain("data-password-strength").And.NotContain("data-password-match");
    }

    [Theory]
    [MemberData(nameof(ToggleTexts))]
    public async Task ChangePassword_EveryPasswordInput_HasLocalizedToggleButton(string language, string show, string hide)
    {
        using var browser = await BrowserOnChangePasswordAsync();

        var html = await GetHtmlAsync(browser, "/account/change-password", language);

        foreach (var id in new[] { "current-password", "new-password", "confirm-password" })
        {
            var toggle = TagWith(html, "data-password-toggle", "#" + id);
            toggle.Should().StartWith("<button", $"{id} needs an eye button").And.Contain("type=\"button\"");
            Attribute(toggle, "aria-label").Should().Be(show);
            Attribute(toggle, "aria-pressed").Should().Be("false");
            Attribute(toggle, "data-hide-label").Should().Be(hide);
        }
    }

    // ---- Strength meter ----

    [Theory]
    [InlineData("es-AR", "Débil", "Regular", "Buena", "Fuerte", "12 caracteres o más", "Una mayúscula", "Una minúscula", "Un número")]
    [InlineData("en-US", "Weak", "Fair", "Good", "Strong", "12 characters or more", "An uppercase letter", "A lowercase letter", "A number")]
    public async Task ChangePassword_NewPassword_HasLocalizedStrengthMeterWithPolicyRules(
        string language, string weak, string fair, string good, string strong,
        string lengthRule, string upperRule, string lowerRule, string digitRule)
    {
        using var browser = await BrowserOnChangePasswordAsync();

        var html = await GetHtmlAsync(browser, "/account/change-password", language);

        var meter = TagWith(html, "data-password-strength", "#new-password");
        meter.Should().NotBeEmpty();
        Attribute(meter, "data-min-length").Should().Be("12");
        Attribute(meter, "data-label-weak").Should().Be(weak);
        Attribute(meter, "data-label-fair").Should().Be(fair);
        Attribute(meter, "data-label-good").Should().Be(good);
        Attribute(meter, "data-label-strong").Should().Be(strong);
        html.Should().Contain("aria-live=\"polite\"");
        foreach (var (rule, text) in new[] { ("length", lengthRule), ("uppercase", upperRule), ("lowercase", lowerRule), ("digit", digitRule) })
        {
            html.Should().MatchRegex($"<li[^>]*data-password-rule=\"{rule}\"[^>]*>[\\s\\S]*?{Regex.Escape(text)}");
        }
    }

    [Fact]
    public async Task ChangePassword_CurrentAndRepeatInputs_HaveNoStrengthMeter()
    {
        using var browser = await BrowserOnChangePasswordAsync();

        var html = await GetHtmlAsync(browser, "/account/change-password", "es-AR");

        Regex.Matches(html, "data-password-strength=\"").Count.Should().Be(1);
        TagWith(html, "data-password-strength", "#current-password").Should().BeEmpty();
        TagWith(html, "data-password-strength", "#confirm-password").Should().BeEmpty();
    }

    [Fact]
    public void StrengthMeterMinimumLength_MatchesTheServerPasswordPolicy()
    {
        using var settings = JsonDocument.Parse(File.ReadAllText(RepositoryFile("SPC.API", "appsettings.json")));
        var policy = settings.RootElement.GetProperty("Security").GetProperty("Identity");
        var script = File.ReadAllText(RepositoryFile("SPC.Web", "wwwroot", "js", "password-fields.js"));
        var component = File.ReadAllText(RepositoryFile("SPC.Web", "Components", "Shared", "PasswordStrength.razor"));

        component.Should().Contain($"MinLength {{ get; set; }} = {policy.GetProperty("PasswordRequiredLength").GetInt32()};");
        policy.GetProperty("PasswordRequireUppercase").GetBoolean().Should().BeTrue();
        policy.GetProperty("PasswordRequireLowercase").GetBoolean().Should().BeTrue();
        policy.GetProperty("PasswordRequireDigit").GetBoolean().Should().BeTrue();
        policy.GetProperty("PasswordRequireNonAlphanumeric").GetBoolean().Should().BeFalse();
        script.Should().Contain("scorePassword");
    }

    // ---- Match feedback ----

    [Theory]
    [InlineData("es-AR", "Las contraseñas coinciden", "Las contraseñas no coinciden")]
    [InlineData("en-US", "Passwords match", "Passwords do not match")]
    public async Task ChangePassword_RepeatInput_HasLocalizedMatchWiring(string language, string match, string mismatch)
    {
        using var browser = await BrowserOnChangePasswordAsync();

        var html = await GetHtmlAsync(browser, "/account/change-password", language);

        TagWith(html, "id", "confirm-password").Should().Contain("data-password-match=\"#new-password\"");
        var message = TagWith(html, "data-password-match-message", "#confirm-password");
        message.Should().NotBeEmpty();
        Attribute(message, "aria-live").Should().Be("polite");
        Attribute(message, "data-match-text").Should().Be(match);
        Attribute(message, "data-mismatch-text").Should().Be(mismatch);
    }

    // ---- Script and CSP ----

    [Fact]
    public async Task Pages_LoadThePasswordFieldsScriptFromAFile_WithoutInlineHandlersOrScript()
    {
        using var browser = _factory.CreateBrowser();

        var html = await GetHtmlAsync(browser, "/login", "es-AR");

        var script = Regex.Match(html, "<script[^>]*\\bsrc=\"(?<src>[^\"]*password-fields[^\"]*\\.js)\"[^>]*>");
        script.Success.Should().BeTrue();
        html.Should().NotMatchRegex("\\son(click|input|change|keyup|keydown|mousedown)=");

        using var asset = await browser.GetAsync("/" + script.Groups["src"].Value.TrimStart('/'));
        asset.StatusCode.Should().Be(HttpStatusCode.OK);
        (await asset.Content.ReadAsStringAsync()).Should().Contain("data-password-toggle");
    }

    // ---- Screens that only render after an interaction (checked on the source) ----

    [Fact]
    public void EveryPasswordInputInTheComponents_HasAnEyeToggle()
    {
        var root = RepositoryFile("SPC.Web", "Components");
        foreach (var file in Directory.EnumerateFiles(root, "*.razor", SearchOption.AllDirectories))
        {
            var source = File.ReadAllText(file);
            var inputs = Regex.Matches(source, "<(?:input|InputText)\\b[^>]*type=\"password\"").Count;
            var toggles = Regex.Matches(source, "<PasswordToggle\\b").Count;
            toggles.Should().Be(inputs, $"{Path.GetRelativePath(root, file)} must pair each password input with a toggle");
        }
    }

    [Fact]
    public void AdminNewPasswordInputs_HaveAStrengthMeter()
    {
        var users = File.ReadAllText(RepositoryFile("SPC.Web", "Components", "Pages", "Users", "Index.razor"));

        users.Should().Contain("<PasswordStrength InputId=\"new-user-password\"");
        users.Should().Contain("<PasswordStrength InputId=\"reset-password\"");
    }
}
