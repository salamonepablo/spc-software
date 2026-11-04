using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using SPC.API.Data.Identity;
using SPC.API.Services.Security;
using SPC.Shared.Security;
using SPC.Tests.Infrastructure;

namespace SPC.Tests.Integration;

/// <summary>
/// API authentication through HTTP (S2, S3, S5, S7 login rate limit).
/// One factory per class with a high login rate limit; each test uses its own user names.
/// </summary>
public class AuthEndpointsTests : IClassFixture<AuthEndpointsTests.AuthApiFactory>
{
    private const string Password = "Compliant1234";
    private const string NewPassword = "Renewed567890";
    private const string GenericLoginError = "Usuario o contraseña incorrectos";
    private const string LockoutError = "Cuenta bloqueada temporalmente. Intente más tarde.";

    private readonly AuthApiFactory _factory;
    private readonly HttpClient _client;

    public AuthEndpointsTests(AuthApiFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    public class AuthApiFactory : SPCWebApplicationFactory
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

    // ---------- helpers ----------

    private async Task<ApplicationUser> CreateUserAsync(
        string userName,
        string role = Roles.Ventas,
        bool mustChangePassword = false,
        bool isActive = true)
    {
        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        await scope.ServiceProvider.GetRequiredService<IRoleSeeder>().SeedAsync();
        var user = new ApplicationUser
        {
            UserName = userName,
            DisplayName = $"Display {userName}",
            MustChangePassword = mustChangePassword,
            IsActive = isActive
        };
        (await userManager.CreateAsync(user, Password)).Succeeded.Should().BeTrue();
        (await userManager.AddToRoleAsync(user, role)).Succeeded.Should().BeTrue();
        return user;
    }

    private async Task<T> WithUserManagerAsync<T>(Func<UserManager<ApplicationUser>, Task<T>> action)
    {
        using var scope = _factory.Services.CreateScope();
        return await action(scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>());
    }

    private Task<HttpResponseMessage> LoginAsync(string userName, string password, string? deviceToken = null) =>
        _client.PostAsJsonAsync("/api/auth/login", new { userName, password, deviceToken });

    private async Task<JsonElement> LoginOkAsync(string userName, string password = Password, string? deviceToken = null)
    {
        var response = await LoginAsync(userName, password, deviceToken);
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private HttpRequestMessage Authorized(HttpMethod method, string url, string accessToken, object? body = null)
    {
        var request = new HttpRequestMessage(method, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }
        return request;
    }

    private Task<HttpResponseMessage> SendAuthorizedAsync(HttpMethod method, string url, string accessToken, object? body = null) =>
        _client.SendAsync(Authorized(method, url, accessToken, body));

    private static async Task<string> ErrorOf(HttpResponseMessage response)
    {
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        return json.GetProperty("error").GetString()!;
    }

    /// <summary>Enrolls TOTP through the API and returns the shared key.</summary>
    private async Task<(string SharedKey, IReadOnlyList<string> RecoveryCodes)> EnableTwoFactorAsync(string userName)
    {
        var login = await LoginOkAsync(userName);
        var accessToken = login.GetProperty("accessToken").GetString()!;

        var setup = await SendAuthorizedAsync(HttpMethod.Post, "/api/auth/2fa/setup", accessToken);
        setup.StatusCode.Should().Be(HttpStatusCode.OK, await setup.Content.ReadAsStringAsync());
        var setupJson = await setup.Content.ReadFromJsonAsync<JsonElement>();
        var sharedKey = setupJson.GetProperty("sharedKey").GetString()!;

        var enable = await SendAuthorizedAsync(HttpMethod.Post, "/api/auth/2fa/enable", accessToken,
            new { code = TotpTestHelper.ComputeCode(sharedKey) });
        enable.StatusCode.Should().Be(HttpStatusCode.OK, await enable.Content.ReadAsStringAsync());
        var codes = (await enable.Content.ReadFromJsonAsync<JsonElement>())
            .GetProperty("recoveryCodes").EnumerateArray().Select(c => c.GetString()!).ToList();
        return (sharedKey, codes);
    }

    private static string CreateAccessToken(string signingKey, DateTime notBefore, DateTime expires, string issuer = "SPC.API", string audience = "SPC")
    {
        var handler = new JsonWebTokenHandler();
        return handler.CreateToken(new SecurityTokenDescriptor
        {
            Issuer = issuer,
            Audience = audience,
            Subject = new ClaimsIdentity([new Claim("sub", "someone"), new Claim("name", "someone")]),
            NotBefore = notBefore,
            IssuedAt = notBefore,
            Expires = expires,
            SigningCredentials = new SigningCredentials(
                new SymmetricSecurityKey(Encoding.UTF8.GetBytes(signingKey)), SecurityAlgorithms.HmacSha256)
        });
    }

    // ---------- login ----------

    [Fact]
    public async Task Login_WithValidCredentials_ReturnsTokens_AndAccessTokenAuthenticatesMe()
    {
        var user = await CreateUserAsync("login.ok");

        var login = await LoginOkAsync("login.ok");

        login.GetProperty("requiresTwoFactor").GetBoolean().Should().BeFalse();
        login.GetProperty("refreshToken").GetString().Should().NotBeNullOrWhiteSpace();
        login.GetProperty("mustChangePassword").GetBoolean().Should().BeFalse();
        login.GetProperty("accessTokenExpiresAtUtc").GetDateTime()
            .Should().BeCloseTo(DateTime.UtcNow.AddMinutes(15), TimeSpan.FromMinutes(1));
        var userJson = login.GetProperty("user");
        userJson.GetProperty("id").GetString().Should().Be(user.Id);
        userJson.GetProperty("userName").GetString().Should().Be("login.ok");
        userJson.GetProperty("displayName").GetString().Should().Be("Display login.ok");
        userJson.GetProperty("roles").EnumerateArray().Select(r => r.GetString()).Should().Equal(Roles.Ventas);

        var me = await SendAuthorizedAsync(HttpMethod.Get, "/api/auth/me", login.GetProperty("accessToken").GetString()!);
        me.StatusCode.Should().Be(HttpStatusCode.OK);
        var meJson = await me.Content.ReadFromJsonAsync<JsonElement>();
        meJson.GetProperty("id").GetString().Should().Be(user.Id);
        meJson.GetProperty("userName").GetString().Should().Be("login.ok");
        meJson.GetProperty("twoFactorEnabled").GetBoolean().Should().BeFalse();
        meJson.GetProperty("mustChangePassword").GetBoolean().Should().BeFalse();
    }

    [Fact]
    public async Task Login_AccessToken_CarriesExpectedClaims()
    {
        var user = await CreateUserAsync("claims.user", Roles.Admin, mustChangePassword: true);

        var login = await LoginOkAsync("claims.user");

        login.GetProperty("mustChangePassword").GetBoolean().Should().BeTrue();
        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(login.GetProperty("accessToken").GetString());
        jwt.Issuer.Should().Be("SPC.API");
        jwt.Audiences.Should().Contain("SPC");
        jwt.Claims.Single(c => c.Type == "sub").Value.Should().Be(user.Id);
        jwt.Claims.Single(c => c.Type == "name").Value.Should().Be("claims.user");
        jwt.Claims.Single(c => c.Type == "display_name").Value.Should().Be("Display claims.user");
        jwt.Claims.Where(c => c.Type == "role").Select(c => c.Value).Should().Equal(Roles.Admin);
        jwt.Claims.Single(c => c.Type == "must_change_password").Value.Should().Be("true");
        (jwt.ValidTo - jwt.IssuedAt).Should().Be(TimeSpan.FromMinutes(15));
    }

    [Fact]
    public async Task Login_WithoutMustChangePassword_OmitsTheClaim()
    {
        await CreateUserAsync("claims.nochange");

        var login = await LoginOkAsync("claims.nochange");

        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(login.GetProperty("accessToken").GetString());
        jwt.Claims.Should().NotContain(c => c.Type == "must_change_password");
    }

    [Fact]
    public async Task Login_WithWrongPassword_Returns401Generic_AndIncrementsAccessFailedCount()
    {
        var user = await CreateUserAsync("login.wrong");

        var response = await LoginAsync("login.wrong", "WrongPassword99");

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await ErrorOf(response)).Should().Be(GenericLoginError);
        var count = await WithUserManagerAsync(async um => await um.GetAccessFailedCountAsync((await um.FindByIdAsync(user.Id))!));
        count.Should().Be(1);
    }

    [Fact]
    public async Task Login_WithUnknownUser_ReturnsSameGenericMessage()
    {
        var response = await LoginAsync("nobody.here", Password);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await ErrorOf(response)).Should().Be(GenericLoginError);
    }

    [Fact]
    public async Task Login_WithInactiveUser_Returns401Generic()
    {
        await CreateUserAsync("login.inactive", isActive: false);

        var response = await LoginAsync("login.inactive", Password);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await ErrorOf(response)).Should().Be(GenericLoginError);
    }

    [Fact]
    public async Task Login_AfterFiveWrongPasswords_ReturnsLockoutMessage_AndRejectsCorrectPassword()
    {
        await CreateUserAsync("login.lock");

        for (var attempt = 1; attempt <= 4; attempt++)
        {
            var wrong = await LoginAsync("login.lock", "WrongPassword99");
            wrong.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
            (await ErrorOf(wrong)).Should().Be(GenericLoginError);
        }

        var fifth = await LoginAsync("login.lock", "WrongPassword99");
        fifth.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await ErrorOf(fifth)).Should().Be(LockoutError);

        var correct = await LoginAsync("login.lock", Password);
        correct.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await ErrorOf(correct)).Should().Be(LockoutError);
        (await correct.Content.ReadAsStringAsync()).Should().NotContain("accessToken\":\"ey");
    }

    [Fact]
    public async Task Login_Success_ResetsAccessFailedCount()
    {
        var user = await CreateUserAsync("login.reset");
        await LoginAsync("login.reset", "WrongPassword99");

        await LoginOkAsync("login.reset");

        var count = await WithUserManagerAsync(async um => await um.GetAccessFailedCountAsync((await um.FindByIdAsync(user.Id))!));
        count.Should().Be(0);
    }

    // ---------- access token validation ----------

    [Fact]
    public async Task Me_WithoutToken_Returns401()
    {
        var response = await _client.GetAsync("/api/auth/me");

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Me_WithExpiredToken_Returns401()
    {
        var token = CreateAccessToken(SPCWebApplicationFactory.TestJwtSigningKey,
            DateTime.UtcNow.AddMinutes(-30), DateTime.UtcNow.AddMinutes(-5));

        var response = await SendAuthorizedAsync(HttpMethod.Get, "/api/auth/me", token);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Me_WithForgedToken_Returns401()
    {
        var token = CreateAccessToken("an-attacker-controlled-signing-key-0123456789",
            DateTime.UtcNow.AddMinutes(-1), DateTime.UtcNow.AddMinutes(10));

        var response = await SendAuthorizedAsync(HttpMethod.Get, "/api/auth/me", token);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Me_WithWrongAudience_Returns401()
    {
        var token = CreateAccessToken(SPCWebApplicationFactory.TestJwtSigningKey,
            DateTime.UtcNow.AddMinutes(-1), DateTime.UtcNow.AddMinutes(10), audience: "other-app");

        var response = await SendAuthorizedAsync(HttpMethod.Get, "/api/auth/me", token);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    // ---------- refresh tokens ----------

    [Fact]
    public async Task RefreshToken_IsStoredHashed()
    {
        var user = await CreateUserAsync("refresh.hash");
        var login = await LoginOkAsync("refresh.hash");
        var raw = login.GetProperty("refreshToken").GetString()!;

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<SPCIdentityDbContext>();
        var stored = db.RefreshTokens.Where(t => t.UserId == user.Id).ToList();

        stored.Should().ContainSingle();
        var expectedHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(raw)));
        stored[0].TokenHash.Should().Be(expectedHash);
        stored[0].TokenHash.Should().NotContain(raw);
        stored[0].ExpiresAtUtc.Should().BeCloseTo(DateTime.UtcNow.AddDays(7), TimeSpan.FromMinutes(1));
    }

    [Fact]
    public async Task Refresh_RotatesToken_AndOldTokenIsRejected()
    {
        await CreateUserAsync("refresh.rotate");
        var login = await LoginOkAsync("refresh.rotate");
        var first = login.GetProperty("refreshToken").GetString()!;

        var refreshed = await _client.PostAsJsonAsync("/api/auth/refresh", new { refreshToken = first });
        refreshed.StatusCode.Should().Be(HttpStatusCode.OK);
        var refreshedJson = await refreshed.Content.ReadFromJsonAsync<JsonElement>();
        var second = refreshedJson.GetProperty("refreshToken").GetString()!;
        second.Should().NotBe(first);
        var me = await SendAuthorizedAsync(HttpMethod.Get, "/api/auth/me", refreshedJson.GetProperty("accessToken").GetString()!);
        me.StatusCode.Should().Be(HttpStatusCode.OK);

        var reused = await _client.PostAsJsonAsync("/api/auth/refresh", new { refreshToken = first });
        reused.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Refresh_ReuseOfRotatedToken_RevokesWholeFamily()
    {
        await CreateUserAsync("refresh.theft");
        var login = await LoginOkAsync("refresh.theft");
        var first = login.GetProperty("refreshToken").GetString()!;
        var refreshed = await _client.PostAsJsonAsync("/api/auth/refresh", new { refreshToken = first });
        var second = (await refreshed.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("refreshToken").GetString()!;

        var reuse = await _client.PostAsJsonAsync("/api/auth/refresh", new { refreshToken = first });
        reuse.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        var legit = await _client.PostAsJsonAsync("/api/auth/refresh", new { refreshToken = second });
        legit.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Refresh_AfterIdleExpiry_IsRejected()
    {
        var user = await CreateUserAsync("refresh.idle");
        var login = await LoginOkAsync("refresh.idle");
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<SPCIdentityDbContext>();
            var token = db.RefreshTokens.Single(t => t.UserId == user.Id);
            token.LastUsedAtUtc = DateTime.UtcNow.AddHours(-9);
            await db.SaveChangesAsync();
        }

        var response = await _client.PostAsJsonAsync("/api/auth/refresh",
            new { refreshToken = login.GetProperty("refreshToken").GetString() });

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Refresh_AfterAbsoluteExpiry_IsRejected()
    {
        var user = await CreateUserAsync("refresh.absolute");
        var login = await LoginOkAsync("refresh.absolute");
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<SPCIdentityDbContext>();
            var token = db.RefreshTokens.Single(t => t.UserId == user.Id);
            token.ExpiresAtUtc = DateTime.UtcNow.AddMinutes(-1);
            await db.SaveChangesAsync();
        }

        var response = await _client.PostAsJsonAsync("/api/auth/refresh",
            new { refreshToken = login.GetProperty("refreshToken").GetString() });

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Refresh_WhenUserWasDeactivated_IsRejected()
    {
        var user = await CreateUserAsync("refresh.deactivated");
        var login = await LoginOkAsync("refresh.deactivated");
        await WithUserManagerAsync(async um =>
        {
            var stored = (await um.FindByIdAsync(user.Id))!;
            stored.IsActive = false;
            return await um.UpdateAsync(stored);
        });

        var response = await _client.PostAsJsonAsync("/api/auth/refresh",
            new { refreshToken = login.GetProperty("refreshToken").GetString() });

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Refresh_WithUnknownToken_Returns401()
    {
        var response = await _client.PostAsJsonAsync("/api/auth/refresh", new { refreshToken = "not-a-real-token" });

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    // ---------- logout ----------

    [Fact]
    public async Task Logout_RevokesRefreshToken()
    {
        await CreateUserAsync("logout.user");
        var login = await LoginOkAsync("logout.user");
        var refreshToken = login.GetProperty("refreshToken").GetString()!;

        var logout = await SendAuthorizedAsync(HttpMethod.Post, "/api/auth/logout",
            login.GetProperty("accessToken").GetString()!, new { refreshToken });
        logout.StatusCode.Should().Be(HttpStatusCode.NoContent);

        var refresh = await _client.PostAsJsonAsync("/api/auth/refresh", new { refreshToken });
        refresh.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Logout_WithoutAccessToken_Returns401_AndKeepsRefreshTokenValid()
    {
        await CreateUserAsync("logout.anon");
        var login = await LoginOkAsync("logout.anon");
        var refreshToken = login.GetProperty("refreshToken").GetString()!;

        var logout = await _client.PostAsJsonAsync("/api/auth/logout", new { refreshToken });
        logout.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        var refresh = await _client.PostAsJsonAsync("/api/auth/refresh", new { refreshToken });
        refresh.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Logout_WithAnotherUsersRefreshToken_DoesNotRevokeIt()
    {
        await CreateUserAsync("logout.owner");
        await CreateUserAsync("logout.other");
        var owner = await LoginOkAsync("logout.owner");
        var other = await LoginOkAsync("logout.other");
        var ownerRefresh = owner.GetProperty("refreshToken").GetString()!;

        var logout = await SendAuthorizedAsync(HttpMethod.Post, "/api/auth/logout",
            other.GetProperty("accessToken").GetString()!, new { refreshToken = ownerRefresh });
        logout.StatusCode.Should().Be(HttpStatusCode.NoContent);

        var refresh = await _client.PostAsJsonAsync("/api/auth/refresh", new { refreshToken = ownerRefresh });
        refresh.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    // ---------- change password ----------

    [Fact]
    public async Task ChangePassword_ClearsFlag_RevokesOldSessions_AndOldPasswordNoLongerWorks()
    {
        var user = await CreateUserAsync("change.user", mustChangePassword: true);
        var login = await LoginOkAsync("change.user");
        var oldRefresh = login.GetProperty("refreshToken").GetString()!;

        var change = await SendAuthorizedAsync(HttpMethod.Post, "/api/auth/change-password",
            login.GetProperty("accessToken").GetString()!, new { currentPassword = Password, newPassword = NewPassword });

        change.StatusCode.Should().Be(HttpStatusCode.OK, await change.Content.ReadAsStringAsync());
        var changeJson = await change.Content.ReadFromJsonAsync<JsonElement>();
        changeJson.GetProperty("mustChangePassword").GetBoolean().Should().BeFalse();
        var newJwt = new JwtSecurityTokenHandler().ReadJwtToken(changeJson.GetProperty("accessToken").GetString());
        newJwt.Claims.Should().NotContain(c => c.Type == "must_change_password");
        var stored = await WithUserManagerAsync(async um => (await um.FindByIdAsync(user.Id))!);
        stored.MustChangePassword.Should().BeFalse();

        (await _client.PostAsJsonAsync("/api/auth/refresh", new { refreshToken = oldRefresh }))
            .StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await _client.PostAsJsonAsync("/api/auth/refresh", new { refreshToken = changeJson.GetProperty("refreshToken").GetString() }))
            .StatusCode.Should().Be(HttpStatusCode.OK);

        var oldLogin = await LoginAsync("change.user", Password);
        oldLogin.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        await LoginOkAsync("change.user", NewPassword);
    }

    [Fact]
    public async Task ChangePassword_WithWeakPassword_Returns400InSpanish_AndKeepsOldPassword()
    {
        await CreateUserAsync("change.weak");
        var login = await LoginOkAsync("change.weak");

        var change = await SendAuthorizedAsync(HttpMethod.Post, "/api/auth/change-password",
            login.GetProperty("accessToken").GetString()!, new { currentPassword = Password, newPassword = "short" });

        change.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var json = await change.Content.ReadFromJsonAsync<JsonElement>();
        var errors = json.GetProperty("errors").EnumerateArray().Select(e => e.GetString()).ToList();
        errors.Should().Contain("La contraseña debe tener al menos 12 caracteres.");
        errors.Should().Contain("La contraseña debe contener al menos una mayúscula.");
        errors.Should().Contain("La contraseña debe contener al menos un número.");
        await LoginOkAsync("change.weak");
    }

    [Fact]
    public async Task ChangePassword_WithWrongCurrentPassword_Returns400()
    {
        await CreateUserAsync("change.mismatch");
        var login = await LoginOkAsync("change.mismatch");

        var change = await SendAuthorizedAsync(HttpMethod.Post, "/api/auth/change-password",
            login.GetProperty("accessToken").GetString()!, new { currentPassword = "WrongPassword99", newPassword = NewPassword });

        change.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var json = await change.Content.ReadFromJsonAsync<JsonElement>();
        json.GetProperty("errors").EnumerateArray().Select(e => e.GetString())
            .Should().Contain("La contraseña actual es incorrecta.");
        await LoginOkAsync("change.mismatch");
    }

    [Fact]
    public async Task MustChangePassword_BlocksTwoFactorManagement_ButAllowsMe()
    {
        await CreateUserAsync("change.blocked", mustChangePassword: true);
        var login = await LoginOkAsync("change.blocked");
        var accessToken = login.GetProperty("accessToken").GetString()!;

        var setup = await SendAuthorizedAsync(HttpMethod.Post, "/api/auth/2fa/setup", accessToken);
        setup.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await ErrorOf(setup)).Should().Be("Debe cambiar la contraseña antes de continuar.");

        var me = await SendAuthorizedAsync(HttpMethod.Get, "/api/auth/me", accessToken);
        me.StatusCode.Should().Be(HttpStatusCode.OK);
        (await me.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("mustChangePassword").GetBoolean().Should().BeTrue();
    }

    // ---------- two-factor ----------

    [Fact]
    public async Task TwoFactorSetup_ReturnsSharedKeyAndAuthenticatorUri()
    {
        await CreateUserAsync("tfa.setup");
        var login = await LoginOkAsync("tfa.setup");

        var setup = await SendAuthorizedAsync(HttpMethod.Post, "/api/auth/2fa/setup", login.GetProperty("accessToken").GetString()!);

        setup.StatusCode.Should().Be(HttpStatusCode.OK);
        var json = await setup.Content.ReadFromJsonAsync<JsonElement>();
        var key = json.GetProperty("sharedKey").GetString()!;
        key.Should().NotBeNullOrWhiteSpace();
        json.GetProperty("authenticatorUri").GetString()
            .Should().Be($"otpauth://totp/SPC:tfa.setup?secret={key}&issuer=SPC&digits=6");
    }

    [Fact]
    public async Task TwoFactorEnable_WithWrongCode_Returns400_AndStaysDisabled()
    {
        var user = await CreateUserAsync("tfa.enable.wrong");
        var login = await LoginOkAsync("tfa.enable.wrong");
        var accessToken = login.GetProperty("accessToken").GetString()!;
        var setup = await SendAuthorizedAsync(HttpMethod.Post, "/api/auth/2fa/setup", accessToken);
        var key = (await setup.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("sharedKey").GetString()!;

        var enable = await SendAuthorizedAsync(HttpMethod.Post, "/api/auth/2fa/enable", accessToken,
            new { code = TotpTestHelper.WrongCode(key) });

        enable.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var enabled = await WithUserManagerAsync(async um => await um.GetTwoFactorEnabledAsync((await um.FindByIdAsync(user.Id))!));
        enabled.Should().BeFalse();
    }

    [Fact]
    public async Task TwoFactor_LoginRequiresCode_WrongCodeIs401AndCounts_ValidCodeReturnsTokens()
    {
        var user = await CreateUserAsync("tfa.flow");
        var (key, recoveryCodes) = await EnableTwoFactorAsync("tfa.flow");
        recoveryCodes.Should().HaveCount(10);

        var login = await LoginOkAsync("tfa.flow");
        login.GetProperty("requiresTwoFactor").GetBoolean().Should().BeTrue();
        login.TryGetProperty("accessToken", out var noAccess).Should().BeFalse(noAccess.ToString());
        var twoFactorToken = login.GetProperty("twoFactorToken").GetString()!;

        var wrong = await _client.PostAsJsonAsync("/api/auth/login/2fa",
            new { twoFactorToken, code = TotpTestHelper.WrongCode(key), rememberDevice = false });
        wrong.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await ErrorOf(wrong)).Should().Be("Código de verificación incorrecto.");
        var count = await WithUserManagerAsync(async um => await um.GetAccessFailedCountAsync((await um.FindByIdAsync(user.Id))!));
        count.Should().Be(1);

        var ok = await _client.PostAsJsonAsync("/api/auth/login/2fa",
            new { twoFactorToken, code = TotpTestHelper.ComputeCode(key), rememberDevice = false });
        ok.StatusCode.Should().Be(HttpStatusCode.OK, await ok.Content.ReadAsStringAsync());
        var okJson = await ok.Content.ReadFromJsonAsync<JsonElement>();
        okJson.GetProperty("accessToken").GetString().Should().NotBeNullOrWhiteSpace();
        okJson.GetProperty("refreshToken").GetString().Should().NotBeNullOrWhiteSpace();
        okJson.TryGetProperty("deviceToken", out var device).Should().BeTrue();
        device.ValueKind.Should().Be(JsonValueKind.Null);

        var me = await SendAuthorizedAsync(HttpMethod.Get, "/api/auth/me", okJson.GetProperty("accessToken").GetString()!);
        (await me.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("twoFactorEnabled").GetBoolean().Should().BeTrue();
    }

    [Fact]
    public async Task TwoFactorToken_IsSingleUse()
    {
        await CreateUserAsync("tfa.single");
        var (key, _) = await EnableTwoFactorAsync("tfa.single");
        var twoFactorToken = (await LoginOkAsync("tfa.single")).GetProperty("twoFactorToken").GetString()!;

        var first = await _client.PostAsJsonAsync("/api/auth/login/2fa",
            new { twoFactorToken, code = TotpTestHelper.ComputeCode(key), rememberDevice = false });
        first.StatusCode.Should().Be(HttpStatusCode.OK);

        var second = await _client.PostAsJsonAsync("/api/auth/login/2fa",
            new { twoFactorToken, code = TotpTestHelper.ComputeCode(key), rememberDevice = false });
        second.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task TwoFactorToken_Expired_IsRejected()
    {
        var user = await CreateUserAsync("tfa.expired");
        var (key, _) = await EnableTwoFactorAsync("tfa.expired");
        var twoFactorToken = (await LoginOkAsync("tfa.expired")).GetProperty("twoFactorToken").GetString()!;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<SPCIdentityDbContext>();
            foreach (var challenge in db.TwoFactorChallenges.Where(c => c.UserId == user.Id))
            {
                challenge.ExpiresAtUtc = DateTime.UtcNow.AddSeconds(-1);
            }
            await db.SaveChangesAsync();
        }

        var response = await _client.PostAsJsonAsync("/api/auth/login/2fa",
            new { twoFactorToken, code = TotpTestHelper.ComputeCode(key), rememberDevice = false });

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task RememberDevice_LetsNextLoginSkipTwoFactor_OnlyForThatUser()
    {
        await CreateUserAsync("tfa.remember");
        await CreateUserAsync("tfa.remember.other");
        var (key, _) = await EnableTwoFactorAsync("tfa.remember");
        await EnableTwoFactorAsync("tfa.remember.other");
        var twoFactorToken = (await LoginOkAsync("tfa.remember")).GetProperty("twoFactorToken").GetString()!;

        var verified = await _client.PostAsJsonAsync("/api/auth/login/2fa",
            new { twoFactorToken, code = TotpTestHelper.ComputeCode(key), rememberDevice = true });
        verified.StatusCode.Should().Be(HttpStatusCode.OK);
        var deviceToken = (await verified.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("deviceToken").GetString()!;
        deviceToken.Should().NotBeNullOrWhiteSpace();

        var next = await LoginOkAsync("tfa.remember", deviceToken: deviceToken);
        next.GetProperty("requiresTwoFactor").GetBoolean().Should().BeFalse();
        next.GetProperty("accessToken").GetString().Should().NotBeNullOrWhiteSpace();

        var other = await LoginOkAsync("tfa.remember.other", deviceToken: deviceToken);
        other.GetProperty("requiresTwoFactor").GetBoolean().Should().BeTrue();

        var noDevice = await LoginOkAsync("tfa.remember");
        noDevice.GetProperty("requiresTwoFactor").GetBoolean().Should().BeTrue();
    }

    [Fact]
    public async Task RememberedDevice_IsStoredHashed_WithThirtyDayExpiry()
    {
        var user = await CreateUserAsync("tfa.device.hash");
        var (key, _) = await EnableTwoFactorAsync("tfa.device.hash");
        var twoFactorToken = (await LoginOkAsync("tfa.device.hash")).GetProperty("twoFactorToken").GetString()!;
        var verified = await _client.PostAsJsonAsync("/api/auth/login/2fa",
            new { twoFactorToken, code = TotpTestHelper.ComputeCode(key), rememberDevice = true });
        var deviceToken = (await verified.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("deviceToken").GetString()!;

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<SPCIdentityDbContext>();
        var device = db.RememberedDevices.Single(d => d.UserId == user.Id);
        device.TokenHash.Should().Be(Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(deviceToken))));
        device.ExpiresAtUtc.Should().BeCloseTo(DateTime.UtcNow.AddDays(30), TimeSpan.FromMinutes(1));
        device.RevokedAtUtc.Should().BeNull();
    }

    [Fact]
    public async Task DisableTwoFactor_RevokesRememberedDevices()
    {
        await CreateUserAsync("tfa.disable");
        var (key, _) = await EnableTwoFactorAsync("tfa.disable");
        var twoFactorToken = (await LoginOkAsync("tfa.disable")).GetProperty("twoFactorToken").GetString()!;
        var verified = await _client.PostAsJsonAsync("/api/auth/login/2fa",
            new { twoFactorToken, code = TotpTestHelper.ComputeCode(key), rememberDevice = true });
        var verifiedJson = await verified.Content.ReadFromJsonAsync<JsonElement>();
        var deviceToken = verifiedJson.GetProperty("deviceToken").GetString()!;

        var disable = await SendAuthorizedAsync(HttpMethod.Post, "/api/auth/2fa/disable",
            verifiedJson.GetProperty("accessToken").GetString()!, new { password = Password });
        disable.StatusCode.Should().Be(HttpStatusCode.NoContent, await disable.Content.ReadAsStringAsync());

        var plain = await LoginOkAsync("tfa.disable");
        plain.GetProperty("requiresTwoFactor").GetBoolean().Should().BeFalse();

        // Re-enabling 2FA must not resurrect the old remembered device.
        var (newKey, _) = await EnableTwoFactorAsync("tfa.disable");
        newKey.Should().NotBe(key);
        var again = await LoginOkAsync("tfa.disable", deviceToken: deviceToken);
        again.GetProperty("requiresTwoFactor").GetBoolean().Should().BeTrue();
    }

    [Fact]
    public async Task DisableTwoFactor_WithWrongPassword_Returns400_AndKeepsTwoFactor()
    {
        var user = await CreateUserAsync("tfa.disable.wrong");
        var (key, _) = await EnableTwoFactorAsync("tfa.disable.wrong");
        var twoFactorToken = (await LoginOkAsync("tfa.disable.wrong")).GetProperty("twoFactorToken").GetString()!;
        var verified = await _client.PostAsJsonAsync("/api/auth/login/2fa",
            new { twoFactorToken, code = TotpTestHelper.ComputeCode(key), rememberDevice = false });
        var accessToken = (await verified.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("accessToken").GetString()!;

        var disable = await SendAuthorizedAsync(HttpMethod.Post, "/api/auth/2fa/disable", accessToken,
            new { password = "WrongPassword99" });

        disable.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var enabled = await WithUserManagerAsync(async um => await um.GetTwoFactorEnabledAsync((await um.FindByIdAsync(user.Id))!));
        enabled.Should().BeTrue();
    }

    [Fact]
    public async Task RememberedDeviceStore_RevokeAllForUser_RevokesDevices()
    {
        var user = await CreateUserAsync("tfa.device.revoke");
        string raw;
        using (var scope = _factory.Services.CreateScope())
        {
            var store = scope.ServiceProvider.GetRequiredService<IRememberedDeviceStore>();
            raw = await store.CreateAsync(user.Id);
            (await store.IsValidAsync(user.Id, raw)).Should().BeTrue();

            await store.RevokeAllForUserAsync(user.Id);
        }

        using (var scope = _factory.Services.CreateScope())
        {
            var store = scope.ServiceProvider.GetRequiredService<IRememberedDeviceStore>();
            (await store.IsValidAsync(user.Id, raw)).Should().BeFalse();
        }
    }

    [Fact]
    public async Task RecoveryCode_WorksOnlyOnce()
    {
        await CreateUserAsync("tfa.recovery");
        var (_, recoveryCodes) = await EnableTwoFactorAsync("tfa.recovery");
        var code = recoveryCodes[0];

        var firstToken = (await LoginOkAsync("tfa.recovery")).GetProperty("twoFactorToken").GetString()!;
        var first = await _client.PostAsJsonAsync("/api/auth/login/recovery",
            new { twoFactorToken = firstToken, recoveryCode = code });
        first.StatusCode.Should().Be(HttpStatusCode.OK, await first.Content.ReadAsStringAsync());
        (await first.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("accessToken").GetString().Should().NotBeNullOrWhiteSpace();

        var secondToken = (await LoginOkAsync("tfa.recovery")).GetProperty("twoFactorToken").GetString()!;
        var second = await _client.PostAsJsonAsync("/api/auth/login/recovery",
            new { twoFactorToken = secondToken, recoveryCode = code });
        second.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await ErrorOf(second)).Should().Be("Código de recuperación incorrecto.");
    }

    [Fact]
    public async Task RegenerateRecoveryCodes_InvalidatesPreviousCodes()
    {
        await CreateUserAsync("tfa.regen");
        var (key, oldCodes) = await EnableTwoFactorAsync("tfa.regen");
        var twoFactorToken = (await LoginOkAsync("tfa.regen")).GetProperty("twoFactorToken").GetString()!;
        var verified = await _client.PostAsJsonAsync("/api/auth/login/2fa",
            new { twoFactorToken, code = TotpTestHelper.ComputeCode(key), rememberDevice = false });
        var accessToken = (await verified.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("accessToken").GetString()!;

        var regen = await SendAuthorizedAsync(HttpMethod.Post, "/api/auth/2fa/recovery-codes", accessToken,
            new { code = TotpTestHelper.ComputeCode(key) });
        regen.StatusCode.Should().Be(HttpStatusCode.OK);
        var newCodes = (await regen.Content.ReadFromJsonAsync<JsonElement>())
            .GetProperty("recoveryCodes").EnumerateArray().Select(c => c.GetString()!).ToList();
        newCodes.Should().HaveCount(10).And.NotIntersectWith(oldCodes);

        var loginToken = (await LoginOkAsync("tfa.regen")).GetProperty("twoFactorToken").GetString()!;
        var old = await _client.PostAsJsonAsync("/api/auth/login/recovery",
            new { twoFactorToken = loginToken, recoveryCode = oldCodes[0] });
        old.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        var fresh = await _client.PostAsJsonAsync("/api/auth/login/recovery",
            new { twoFactorToken = loginToken, recoveryCode = newCodes[0] });
        fresh.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    // ---------- configuration ----------

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("too-short-key-31-bytes-long-xxx")]
    public void JwtOptionsValidator_RejectsMissingOrShortSigningKey(string? signingKey)
    {
        var result = new JwtOptionsValidator().Validate(null, new JwtOptions
        {
            Issuer = "SPC.API",
            Audience = "SPC",
            SigningKey = signingKey
        });

        result.Failed.Should().BeTrue();
        result.FailureMessage.Should().Contain("Security:Jwt:SigningKey");
    }

    [Fact]
    public void JwtOptionsValidator_AcceptsThirtyTwoByteKey_AndDefaultsMatchSpec()
    {
        var options = new JwtOptions { Issuer = "SPC.API", Audience = "SPC", SigningKey = new string('k', 32) };

        new JwtOptionsValidator().Validate(null, options).Succeeded.Should().BeTrue();
        options.AccessTokenMinutes.Should().Be(15);
        options.RefreshTokenIdleHours.Should().Be(8);
        options.RefreshTokenAbsoluteDays.Should().Be(7);
        options.RememberedDeviceDays.Should().Be(30);
    }

    [Fact]
    public void JwtOptions_BoundInTheApp_UseTheTestKey()
    {
        var options = _factory.Services.GetRequiredService<IOptions<JwtOptions>>().Value;

        options.SigningKey.Should().Be(SPCWebApplicationFactory.TestJwtSigningKey);
    }
}

/// <summary>
/// Login rate limit (S7) on its own factory so the shared limiter partition is not exhausted by other tests.
/// </summary>
public class AuthRateLimitTests
{
    [Fact]
    public async Task Login_BeyondPermitLimit_Returns429()
    {
        using var factory = new SPCWebApplicationFactory().WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Security:RateLimit:LoginPermitLimit"] = "2"
            })));
        var client = factory.CreateClient();
        var body = new { userName = "nobody", password = "WrongPassword99" };

        (await client.PostAsJsonAsync("/api/auth/login", body)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await client.PostAsJsonAsync("/api/auth/login", body)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        var limited = await client.PostAsJsonAsync("/api/auth/login", body);
        limited.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);

        var twoFactor = await client.PostAsJsonAsync("/api/auth/login/2fa",
            new { twoFactorToken = "x", code = "000000", rememberDevice = false });
        twoFactor.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);

        // Endpoints outside the login policy are not limited.
        (await client.GetAsync("/api/license")).StatusCode.Should().Be(HttpStatusCode.OK);
    }
}
