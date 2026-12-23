using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using SPC.Shared.Security;
using SPC.Tests.Infrastructure;

namespace SPC.Tests.Integration;

/// <summary>
/// Preferred UI language of the current user (i18n S1, S2): exposed by /api/auth/me and the login response,
/// changeable through PUT /api/auth/me/language.
/// </summary>
public class PreferredLanguageTests : IClassFixture<PreferredLanguageTests.LanguageApiFactory>
{
    private readonly LanguageApiFactory _factory;
    private readonly HttpClient _client;

    public PreferredLanguageTests(LanguageApiFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    public class LanguageApiFactory : SPCWebApplicationFactory
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Security:RateLimit:LoginPermitLimit"] = "10000"
            }));
        }
    }

    private async Task<string> SignInAsync(string userName)
    {
        await UsersEndpointsTests.SeedAsync(_factory);
        await UsersEndpointsTests.CreateUserAsync(_client, userName, Roles.Ventas);
        var tokens = await UsersEndpointsTests.LoginWithChangedPasswordAsync(_client, userName);
        return tokens.GetProperty("accessToken").GetString()!;
    }

    private Task<HttpResponseMessage> SetLanguageAsync(string token, object body) =>
        _client.SendAsync(UsersEndpointsTests.AsBearer(HttpMethod.Put, "/api/auth/me/language", token, body));

    private async Task<JsonElement> MeAsync(string token)
    {
        var response = await _client.SendAsync(UsersEndpointsTests.AsBearer(HttpMethod.Get, "/api/auth/me", token));
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static string? Language(JsonElement me) =>
        me.GetProperty("preferredLanguage").ValueKind == JsonValueKind.Null ? null : me.GetProperty("preferredLanguage").GetString();

    [Fact]
    public async Task Me_NewUser_HasNoPreferredLanguage_AndKeepsExistingFields()
    {
        var token = await SignInAsync("lang.new");

        var me = await MeAsync(token);

        Language(me).Should().BeNull();
        me.GetProperty("userName").GetString().Should().Be("lang.new");
        me.TryGetProperty("roles", out _).Should().BeTrue();
        me.TryGetProperty("twoFactorEnabled", out _).Should().BeTrue();
    }

    [Theory]
    [InlineData("en-US")]
    [InlineData("es-AR")]
    public async Task SetLanguage_AllowedValue_IsStoredAndReturnedByMe(string language)
    {
        var token = await SignInAsync("lang.set." + language.ToLowerInvariant());

        var response = await SetLanguageAsync(token, new { language });

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        Language(await MeAsync(token)).Should().Be(language);
    }

    [Fact]
    public async Task SetLanguage_IsExposedByLoginResponse()
    {
        var token = await SignInAsync("lang.login");
        (await SetLanguageAsync(token, new { language = "en-US" })).StatusCode.Should().Be(HttpStatusCode.NoContent);

        var login = await UsersEndpointsTests.LoginOkAsync(_client, "lang.login", UsersEndpointsTests.NewPassword);

        login.GetProperty("user").GetProperty("preferredLanguage").GetString().Should().Be("en-US");
    }

    [Theory]
    [InlineData("fr-FR")]
    [InlineData("english")]
    [InlineData("en")]
    public async Task SetLanguage_UnsupportedValue_Returns400AndKeepsStoredValue(string language)
    {
        var token = await SignInAsync("lang.bad." + language.ToLowerInvariant());
        (await SetLanguageAsync(token, new { language = "en-US" })).StatusCode.Should().Be(HttpStatusCode.NoContent);

        var response = await SetLanguageAsync(token, new { language });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var error = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("error").GetString();
        error.Should().Contain("es-AR").And.Contain("en-US");
        Language(await MeAsync(token)).Should().Be("en-US");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public async Task SetLanguage_NullOrEmpty_ClearsThePreference(string? language)
    {
        var token = await SignInAsync("lang.clear." + (language is null ? "null" : language.Length.ToString()));
        (await SetLanguageAsync(token, new { language = "en-US" })).StatusCode.Should().Be(HttpStatusCode.NoContent);

        var response = await SetLanguageAsync(token, new { language });

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        Language(await MeAsync(token)).Should().BeNull();
    }

    [Fact]
    public async Task SetLanguage_WithoutToken_Returns401()
    {
        var response = await _client.PutAsJsonAsync("/api/auth/me/language", new { language = "en-US" });

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task SetLanguage_WhileMustChangePassword_IsAllowedLikeMe()
    {
        await UsersEndpointsTests.SeedAsync(_factory);
        await UsersEndpointsTests.CreateUserAsync(_client, "lang.mustchange", Roles.Ventas);
        var first = await UsersEndpointsTests.LoginOkAsync(_client, "lang.mustchange");
        var token = first.GetProperty("accessToken").GetString()!;

        var response = await SetLanguageAsync(token, new { language = "en-US" });

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        Language(await MeAsync(token)).Should().Be("en-US");
    }
}
