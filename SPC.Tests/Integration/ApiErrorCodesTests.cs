using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SPC.API.Data.Identity;
using SPC.API.Services.Security;
using SPC.Shared.Security;
using SPC.Tests.Infrastructure;

namespace SPC.Tests.Integration;

/// <summary>
/// Stable machine codes next to the Spanish error texts of /api/auth/* (i18n S1, S2): purely additive, the existing
/// <c>error</c>/<c>errors</c> fields, status codes and texts stay identical.
/// </summary>
public class AuthErrorCodesEndpointTests : IClassFixture<AuthErrorCodesEndpointTests.CodesApiFactory>
{
    private readonly CodesApiFactory _factory;
    private readonly HttpClient _client;

    public AuthErrorCodesEndpointTests(CodesApiFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    public class CodesApiFactory : SPCWebApplicationFactory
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

    private Task<HttpResponseMessage> SendAsync(HttpMethod method, string url, string token, object? body = null) =>
        _client.SendAsync(UsersEndpointsTests.AsBearer(method, url, token, body));

    private async Task<string> EnableTwoFactorAsync(string token)
    {
        var setup = await SendAsync(HttpMethod.Post, "/api/auth/2fa/setup", token);
        var key = (await setup.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("sharedKey").GetString()!;
        var enable = await SendAsync(HttpMethod.Post, "/api/auth/2fa/enable", token, new { code = TotpTestHelper.ComputeCode(key) });
        enable.StatusCode.Should().Be(HttpStatusCode.OK, await enable.Content.ReadAsStringAsync());
        return key;
    }

    private static async Task AssertErrorAsync(HttpResponseMessage response, HttpStatusCode status, string error, string code)
    {
        var body = await response.Content.ReadAsStringAsync();
        response.StatusCode.Should().Be(status, body);
        var json = JsonDocument.Parse(body).RootElement;
        json.GetProperty("error").GetString().Should().Be(error);
        json.GetProperty("code").GetString().Should().Be(code);
    }

    [Fact]
    public async Task Login_WithWrongPassword_HasInvalidCredentialsCode()
    {
        await SignInAsync("code.login");

        var response = await UsersEndpointsTests.LoginAsync(_client, "code.login", "WrongPassword99");

        await AssertErrorAsync(response, HttpStatusCode.Unauthorized, "Usuario o contraseña incorrectos", AuthErrorCodes.InvalidCredentials);
    }

    [Fact]
    public async Task Login_WithUnknownUser_HasTheSameCode()
    {
        var response = await UsersEndpointsTests.LoginAsync(_client, "code.nobody", "WrongPassword99");

        await AssertErrorAsync(response, HttpStatusCode.Unauthorized, "Usuario o contraseña incorrectos", AuthErrorCodes.InvalidCredentials);
    }

    [Fact]
    public async Task TwoFactorLogin_WithUnknownChallenge_HasChallengeCode()
    {
        var response = await _client.PostAsJsonAsync("/api/auth/login/2fa", new { twoFactorToken = "nope", code = "123456" });

        await AssertErrorAsync(response, HttpStatusCode.Unauthorized,
            "La verificación expiró o no es válida. Inicie sesión nuevamente.", AuthErrorCodes.InvalidTwoFactorChallenge);
    }

    [Fact]
    public async Task RecoveryLogin_WithUnknownChallenge_HasChallengeCode()
    {
        var response = await _client.PostAsJsonAsync("/api/auth/login/recovery", new { twoFactorToken = "nope", recoveryCode = "AAAA-BBBB" });

        await AssertErrorAsync(response, HttpStatusCode.Unauthorized,
            "La verificación expiró o no es válida. Inicie sesión nuevamente.", AuthErrorCodes.InvalidTwoFactorChallenge);
    }

    [Fact]
    public async Task TwoFactorLogin_WithWrongCode_HasInvalidCodeCode()
    {
        var token = await SignInAsync("code.2fa.login");
        await EnableTwoFactorAsync(token);
        var login = await UsersEndpointsTests.LoginOkAsync(_client, "code.2fa.login", UsersEndpointsTests.NewPassword);

        var response = await _client.PostAsJsonAsync("/api/auth/login/2fa",
            new { twoFactorToken = login.GetProperty("twoFactorToken").GetString(), code = "000000" });

        await AssertErrorAsync(response, HttpStatusCode.Unauthorized, "Código de verificación incorrecto.", AuthErrorCodes.InvalidTwoFactorCode);
    }

    [Fact]
    public async Task RecoveryLogin_WithWrongRecoveryCode_HasInvalidRecoveryCode()
    {
        var token = await SignInAsync("code.recovery.login");
        await EnableTwoFactorAsync(token);
        var login = await UsersEndpointsTests.LoginOkAsync(_client, "code.recovery.login", UsersEndpointsTests.NewPassword);

        var response = await _client.PostAsJsonAsync("/api/auth/login/recovery",
            new { twoFactorToken = login.GetProperty("twoFactorToken").GetString(), recoveryCode = "AAAAA-BBBBB" });

        await AssertErrorAsync(response, HttpStatusCode.Unauthorized, "Código de recuperación incorrecto.", AuthErrorCodes.InvalidRecoveryCode);
    }

    [Fact]
    public async Task Refresh_WithUnknownToken_HasInvalidRefreshTokenCode()
    {
        var response = await _client.PostAsJsonAsync("/api/auth/refresh", new { refreshToken = "unknown" });

        await AssertErrorAsync(response, HttpStatusCode.Unauthorized, "La sesión expiró. Inicie sesión nuevamente.", AuthErrorCodes.InvalidRefreshToken);
    }

    [Fact]
    public async Task TwoFactorManagement_WhileMustChangePassword_HasMustChangePasswordCode()
    {
        await UsersEndpointsTests.SeedAsync(_factory);
        await UsersEndpointsTests.CreateUserAsync(_client, "code.mustchange", Roles.Ventas);
        var first = await UsersEndpointsTests.LoginOkAsync(_client, "code.mustchange");

        var response = await SendAsync(HttpMethod.Post, "/api/auth/2fa/setup", first.GetProperty("accessToken").GetString()!);

        await AssertErrorAsync(response, HttpStatusCode.Forbidden, "Debe cambiar la contraseña antes de continuar.", AuthErrorCodes.MustChangePassword);
    }

    [Fact]
    public async Task ChangePassword_WithWeakPassword_HasParallelCodes_AndTheMinimumLengthParameter()
    {
        var token = await SignInAsync("code.weak");

        var response = await SendAsync(HttpMethod.Post, "/api/auth/change-password", token,
            new { currentPassword = UsersEndpointsTests.NewPassword, newPassword = "short" });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        json.GetProperty("error").GetString().Should().Be("No se pudo cambiar la contraseña.");
        json.GetProperty("code").GetString().Should().Be(AuthErrorCodes.PasswordChangeFailed);
        var errors = json.GetProperty("errors").EnumerateArray().Select(e => e.GetString()).ToList();
        var codes = json.GetProperty("codes").EnumerateArray().Select(e => e.GetString()).ToList();
        var parameters = json.GetProperty("parameters").EnumerateArray().ToList();
        codes.Should().HaveSameCount(errors);
        parameters.Should().HaveSameCount(errors);
        codes.Should().Contain([AuthErrorCodes.PasswordTooShort, AuthErrorCodes.PasswordRequiresUpper, AuthErrorCodes.PasswordRequiresDigit]);
        var tooShort = codes.IndexOf(AuthErrorCodes.PasswordTooShort);
        errors[tooShort].Should().Be("La contraseña debe tener al menos 12 caracteres.");
        parameters[tooShort].GetInt32().Should().Be(12);
        parameters[codes.IndexOf(AuthErrorCodes.PasswordRequiresUpper)].ValueKind.Should().Be(JsonValueKind.Null);
    }

    [Fact]
    public async Task ChangePassword_WithWrongCurrentPassword_HasMismatchCode()
    {
        var token = await SignInAsync("code.mismatch");

        var response = await SendAsync(HttpMethod.Post, "/api/auth/change-password", token,
            new { currentPassword = "WrongPassword99", newPassword = "Another1234567" });

        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        json.GetProperty("errors").EnumerateArray().Select(e => e.GetString()).Should().Equal("La contraseña actual es incorrecta.");
        json.GetProperty("codes").EnumerateArray().Select(e => e.GetString()).Should().Equal(AuthErrorCodes.PasswordMismatch);
    }

    [Fact]
    public async Task SetLanguage_Unsupported_HasLanguageUnsupportedCode()
    {
        var token = await SignInAsync("code.language");

        var response = await SendAsync(HttpMethod.Put, "/api/auth/me/language", token, new { language = "fr-FR" });

        await AssertErrorAsync(response, HttpStatusCode.BadRequest, "Idioma no soportado. Use es-AR o en-US.", AuthErrorCodes.LanguageUnsupported);
    }

    [Fact]
    public async Task TwoFactorManagement_Errors_HaveTheirCodes()
    {
        var token = await SignInAsync("code.2fa.manage");

        await AssertErrorAsync(await SendAsync(HttpMethod.Post, "/api/auth/2fa/enable", token, new { code = "123456" }),
            HttpStatusCode.BadRequest, "Primero genere la clave de verificación.", AuthErrorCodes.TwoFactorSetupRequired);
        await AssertErrorAsync(await SendAsync(HttpMethod.Post, "/api/auth/2fa/disable", token, new { password = "x" }),
            HttpStatusCode.BadRequest, "La verificación en dos pasos no está activa.", AuthErrorCodes.TwoFactorNotEnabled);
        await AssertErrorAsync(await SendAsync(HttpMethod.Post, "/api/auth/2fa/recovery-codes", token, new { code = "123456" }),
            HttpStatusCode.BadRequest, "La verificación en dos pasos no está activa.", AuthErrorCodes.TwoFactorNotEnabled);

        var key = await EnableTwoFactorAsync(token);

        await AssertErrorAsync(await SendAsync(HttpMethod.Post, "/api/auth/2fa/setup", token),
            HttpStatusCode.BadRequest, "La verificación en dos pasos ya está activa.", AuthErrorCodes.TwoFactorAlreadyEnabled);
        await AssertErrorAsync(await SendAsync(HttpMethod.Post, "/api/auth/2fa/enable", token, new { code = TotpTestHelper.ComputeCode(key) }),
            HttpStatusCode.BadRequest, "La verificación en dos pasos ya está activa.", AuthErrorCodes.TwoFactorAlreadyEnabled);
        await AssertErrorAsync(await SendAsync(HttpMethod.Post, "/api/auth/2fa/disable", token, new { }),
            HttpStatusCode.BadRequest, "Ingrese el código de verificación o la contraseña.", AuthErrorCodes.TwoFactorConfirmationRequired);
        await AssertErrorAsync(await SendAsync(HttpMethod.Post, "/api/auth/2fa/disable", token, new { password = "WrongPassword99" }),
            HttpStatusCode.BadRequest, "Contraseña incorrecta.", AuthErrorCodes.InvalidPassword);
        await AssertErrorAsync(await SendAsync(HttpMethod.Post, "/api/auth/2fa/disable", token, new { code = "000000" }),
            HttpStatusCode.BadRequest, "Código de verificación incorrecto.", AuthErrorCodes.InvalidTwoFactorCode);
        await AssertErrorAsync(await SendAsync(HttpMethod.Post, "/api/auth/2fa/recovery-codes", token, new { code = "000000" }),
            HttpStatusCode.BadRequest, "Código de verificación incorrecto.", AuthErrorCodes.InvalidTwoFactorCode);
    }

    [Fact]
    public async Task SuccessfulResponses_AreUnchanged_AndCarryNoCode()
    {
        var token = await SignInAsync("code.success");

        var me = await SendAsync(HttpMethod.Get, "/api/auth/me", token);

        me.StatusCode.Should().Be(HttpStatusCode.OK);
        (await me.Content.ReadFromJsonAsync<JsonElement>()).TryGetProperty("code", out _).Should().BeFalse();
    }
}

/// <summary>
/// Stable machine codes of /api/users/* errors (i18n S1, S2); the Spanish texts stay as they were.
/// </summary>
public class UsersErrorCodesEndpointTests : IClassFixture<UsersEndpointsTests.UsersApiFactory>
{
    private readonly UsersEndpointsTests.UsersApiFactory _factory;
    private readonly HttpClient _client;

    public UsersErrorCodesEndpointTests(UsersEndpointsTests.UsersApiFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    private Task<HttpResponseMessage> AdminAsync(HttpMethod method, string url, object? body = null) =>
        _client.SendAsync(UsersEndpointsTests.AsHeaderUser(method, url, body));

    private static async Task<JsonElement> AssertErrorAsync(HttpResponseMessage response, HttpStatusCode status, string error, string code)
    {
        var body = await response.Content.ReadAsStringAsync();
        response.StatusCode.Should().Be(status, body);
        var json = JsonDocument.Parse(body).RootElement;
        json.GetProperty("error").GetString().Should().Be(error);
        json.GetProperty("code").GetString().Should().Be(code);
        return json;
    }

    private object NewUser(string userName, string? role = null, string? displayName = null, string? password = null, int? salesRepId = null) =>
        new
        {
            userName,
            displayName = displayName ?? $"Display {userName}",
            role = role ?? Roles.Ventas,
            initialPassword = password ?? UsersEndpointsTests.Password,
            salesRepId
        };

    [Theory]
    [InlineData("GET", "")]
    [InlineData("PUT", "")]
    [InlineData("POST", "/disable")]
    [InlineData("POST", "/enable")]
    [InlineData("POST", "/reset-password")]
    [InlineData("POST", "/reset-2fa")]
    [InlineData("POST", "/unlock")]
    public async Task UnknownUser_HasNotFoundCode(string method, string suffix)
    {
        object? body = suffix == "/reset-password" ? new { newPassword = "Another1234567" }
            : method == "PUT" ? new { displayName = "X", role = Roles.Ventas } : null;

        var response = await AdminAsync(new HttpMethod(method), $"/api/users/does-not-exist{suffix}", body);

        await AssertErrorAsync(response, HttpStatusCode.NotFound, "Usuario no encontrado", AuthErrorCodes.UserNotFound);
    }

    [Fact]
    public async Task Create_InvalidInput_HasTheMatchingCodes()
    {
        await UsersEndpointsTests.SeedAsync(_factory);
        await UsersEndpointsTests.CreateUserAsync(_client, "codes.duplicate", Roles.Ventas);

        await AssertErrorAsync(await AdminAsync(HttpMethod.Post, "/api/users", NewUser("  ")),
            HttpStatusCode.BadRequest, "El nombre de usuario es obligatorio", AuthErrorCodes.UserNameRequired);
        await AssertErrorAsync(await AdminAsync(HttpMethod.Post, "/api/users", NewUser("codes.noname", displayName: " ")),
            HttpStatusCode.BadRequest, "El nombre para mostrar es obligatorio", AuthErrorCodes.DisplayNameRequired);
        await AssertErrorAsync(await AdminAsync(HttpMethod.Post, "/api/users", NewUser("codes.role", role: "Nope")),
            HttpStatusCode.BadRequest, "Rol inválido", AuthErrorCodes.InvalidRole);
        await AssertErrorAsync(await AdminAsync(HttpMethod.Post, "/api/users", NewUser("codes.rep", salesRepId: 502)),
            HttpStatusCode.BadRequest, "Vendedor no encontrado", AuthErrorCodes.SalesRepNotFound);
        await AssertErrorAsync(await AdminAsync(HttpMethod.Post, "/api/users", NewUser("codes.duplicate")),
            HttpStatusCode.BadRequest, "El usuario ya existe", AuthErrorCodes.DuplicateUserName);
    }

    [Fact]
    public async Task Create_WithWeakPassword_HasPolicyCode_AndParallelCodes()
    {
        await UsersEndpointsTests.SeedAsync(_factory);

        var response = await AdminAsync(HttpMethod.Post, "/api/users", NewUser("codes.weak", password: "short"));

        var json = await AssertErrorAsync(response, HttpStatusCode.BadRequest, "La contraseña no cumple la política", AuthErrorCodes.PasswordPolicy);
        var errors = json.GetProperty("errors").EnumerateArray().Select(e => e.GetString()).ToList();
        var codes = json.GetProperty("codes").EnumerateArray().Select(e => e.GetString()).ToList();
        codes.Should().HaveSameCount(errors).And.Contain(AuthErrorCodes.PasswordTooShort);
        json.GetProperty("parameters")[codes.IndexOf(AuthErrorCodes.PasswordTooShort)].GetInt32().Should().Be(12);
    }

    [Fact]
    public async Task ResetPassword_WithWeakPassword_HasPolicyCode()
    {
        await UsersEndpointsTests.SeedAsync(_factory);
        var id = (await UsersEndpointsTests.CreateUserAsync(_client, "codes.reset", Roles.Ventas)).GetProperty("id").GetString();

        var response = await AdminAsync(HttpMethod.Post, $"/api/users/{id}/reset-password", new { newPassword = "short" });

        var json = await AssertErrorAsync(response, HttpStatusCode.BadRequest, "La contraseña no cumple la política", AuthErrorCodes.PasswordPolicy);
        json.GetProperty("codes").EnumerateArray().Select(e => e.GetString()).Should().Contain(AuthErrorCodes.PasswordTooShort);
    }

    [Fact]
    public async Task Update_InvalidRole_HasInvalidRoleCode()
    {
        await UsersEndpointsTests.SeedAsync(_factory);
        var id = (await UsersEndpointsTests.CreateUserAsync(_client, "codes.update", Roles.Ventas)).GetProperty("id").GetString();

        var response = await AdminAsync(HttpMethod.Put, $"/api/users/{id}", new { displayName = "Name", role = "Nope" });

        await AssertErrorAsync(response, HttpStatusCode.BadRequest, "Rol inválido", AuthErrorCodes.InvalidRole);
    }
}

/// <summary>
/// Codes of the self-protection and last-active-admin rules; each test gets its own host so the admin count is known.
/// </summary>
public class UsersAdminSafetyErrorCodesTests : IDisposable
{
    private readonly UsersEndpointsTests.UsersApiFactory _factory = new();
    private readonly HttpClient _client;

    public UsersAdminSafetyErrorCodesTests() => _client = _factory.CreateClient();

    public void Dispose()
    {
        _client.Dispose();
        _factory.Dispose();
    }

    private async Task<(string Id, string AccessToken)> CreateAdminSessionAsync(string userName)
    {
        await UsersEndpointsTests.SeedAsync(_factory);
        var id = (await UsersEndpointsTests.CreateUserAsync(_client, userName, Roles.Admin)).GetProperty("id").GetString()!;
        var session = await UsersEndpointsTests.LoginWithChangedPasswordAsync(_client, userName);
        return (id, session.GetProperty("accessToken").GetString()!);
    }

    private static async Task AssertCodeAsync(HttpResponseMessage response, string error, string code)
    {
        var body = await response.Content.ReadAsStringAsync();
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest, body);
        var json = JsonDocument.Parse(body).RootElement;
        json.GetProperty("error").GetString().Should().Be(error);
        json.GetProperty("code").GetString().Should().Be(code);
    }

    [Fact]
    public async Task DisableSelf_HasCannotDisableSelfCode()
    {
        var (id, token) = await CreateAdminSessionAsync("codes.self.disable");
        await CreateAdminSessionAsync("codes.other.admin");

        var response = await _client.SendAsync(UsersEndpointsTests.AsBearer(HttpMethod.Post, $"/api/users/{id}/disable", token));

        await AssertCodeAsync(response, "No puede desactivar su propio usuario", AuthErrorCodes.CannotDisableSelf);
    }

    [Fact]
    public async Task DemoteSelf_HasCannotDemoteSelfCode()
    {
        var (id, token) = await CreateAdminSessionAsync("codes.self.demote");
        await CreateAdminSessionAsync("codes.other.admin");

        var response = await _client.SendAsync(UsersEndpointsTests.AsBearer(HttpMethod.Put, $"/api/users/{id}", token,
            new { displayName = "Self", role = Roles.Ventas }));

        await AssertCodeAsync(response, "No puede quitarse el rol de administrador", AuthErrorCodes.CannotDemoteSelf);
    }

    [Fact]
    public async Task DisableOrDemoteLastAdmin_HasLastAdminCode()
    {
        var (id, _) = await CreateAdminSessionAsync("codes.last.admin");

        var disable = await _client.SendAsync(UsersEndpointsTests.AsHeaderUser(HttpMethod.Post, $"/api/users/{id}/disable"));
        var demote = await _client.SendAsync(UsersEndpointsTests.AsHeaderUser(HttpMethod.Put, $"/api/users/{id}",
            new { displayName = "Demoted", role = Roles.Consulta }));

        await AssertCodeAsync(disable, UsersEndpointsTests.LastAdminError, AuthErrorCodes.LastActiveAdmin);
        await AssertCodeAsync(demote, UsersEndpointsTests.LastAdminError, AuthErrorCodes.LastActiveAdmin);
    }
}

/// <summary>
/// Identity errors are mapped to a Spanish text and a code; nothing leaks Identity's English description.
/// </summary>
public class AuthMessagesCodeMappingTests
{
    private static readonly IdentityOptions Options = new() { Password = { RequiredLength = 14, RequiredUniqueChars = 3 } };

    [Theory]
    [InlineData("PasswordMismatch", AuthErrorCodes.PasswordMismatch, "La contraseña actual es incorrecta.", null)]
    [InlineData("PasswordTooShort", AuthErrorCodes.PasswordTooShort, "La contraseña debe tener al menos 14 caracteres.", 14)]
    [InlineData("PasswordRequiresUpper", AuthErrorCodes.PasswordRequiresUpper, "La contraseña debe contener al menos una mayúscula.", null)]
    [InlineData("PasswordRequiresLower", AuthErrorCodes.PasswordRequiresLower, "La contraseña debe contener al menos una minúscula.", null)]
    [InlineData("PasswordRequiresDigit", AuthErrorCodes.PasswordRequiresDigit, "La contraseña debe contener al menos un número.", null)]
    [InlineData("PasswordRequiresNonAlphanumeric", AuthErrorCodes.PasswordRequiresNonAlphanumeric, "La contraseña debe contener al menos un símbolo.", null)]
    [InlineData("PasswordRequiresUniqueChars", AuthErrorCodes.PasswordRequiresUniqueChars, "La contraseña debe tener al menos 3 caracteres distintos.", 3)]
    [InlineData("DuplicateUserName", AuthErrorCodes.DuplicateUserName, "El usuario ya existe", null)]
    [InlineData("InvalidUserName", AuthErrorCodes.InvalidUserName, "El nombre de usuario no es válido.", null)]
    [InlineData("InvalidEmail", AuthErrorCodes.InvalidEmail, "El correo electrónico no es válido.", null)]
    [InlineData("DuplicateEmail", AuthErrorCodes.DuplicateEmail, "El correo electrónico ya está en uso.", null)]
    [InlineData("ConcurrencyFailure", AuthErrorCodes.ConcurrencyFailure, "Otro usuario modificó el registro. Intente nuevamente.", null)]
    public void Describe_MapsIdentityErrors_ToSpanishTextCodeAndParameter(string identityCode, string code, string text, int? parameter)
    {
        var detail = AuthMessages.Describe([new IdentityError { Code = identityCode, Description = "English description" }], Options).Single();

        detail.Code.Should().Be(code);
        detail.Text.Should().Be(text);
        detail.Parameter.Should().Be(parameter);
    }

    [Fact]
    public void Describe_UnknownIdentityError_GetsTheGenericCodeAndSpanishText_NotTheEnglishDescription()
    {
        var detail = AuthMessages.Describe([new IdentityError { Code = "SomethingNew", Description = "Something new happened." }], Options).Single();

        detail.Code.Should().Be(AuthErrorCodes.Unknown);
        detail.Text.Should().Be("No se pudo completar la operación.").And.NotContain("Something");
    }

    [Fact]
    public void Translate_KeepsReturningTheSameTextsAsDescribe()
    {
        IdentityError[] errors =
        [
            new() { Code = "PasswordTooShort" }, new() { Code = "DuplicateUserName" }, new() { Code = "Other", Description = "x" }
        ];

        AuthMessages.Translate(errors, Options).Should().Equal(AuthMessages.Describe(errors, Options).Select(detail => detail.Text));
    }

    [Theory]
    [InlineData(AuthFailure.InvalidCredentials, AuthErrorCodes.InvalidCredentials, "Usuario o contraseña incorrectos")]
    [InlineData(AuthFailure.LockedOut, AuthErrorCodes.LockedOut, "Cuenta bloqueada temporalmente. Intente más tarde.")]
    [InlineData(AuthFailure.InvalidTwoFactorChallenge, AuthErrorCodes.InvalidTwoFactorChallenge, "La verificación expiró o no es válida. Inicie sesión nuevamente.")]
    [InlineData(AuthFailure.InvalidTwoFactorCode, AuthErrorCodes.InvalidTwoFactorCode, "Código de verificación incorrecto.")]
    [InlineData(AuthFailure.InvalidRecoveryCode, AuthErrorCodes.InvalidRecoveryCode, "Código de recuperación incorrecto.")]
    [InlineData(AuthFailure.InvalidRefreshToken, AuthErrorCodes.InvalidRefreshToken, "La sesión expiró. Inicie sesión nuevamente.")]
    public void Describe_AuthFailure_HasTextAndCode(AuthFailure failure, string code, string text)
    {
        var detail = AuthMessages.Describe(failure);

        detail.Code.Should().Be(code);
        detail.Text.Should().Be(text);
    }

    [Fact]
    public void AuthFailure_EveryValueHasADistinctCode()
    {
        var codes = Enum.GetValues<AuthFailure>().Select(failure => AuthMessages.Describe(failure).Code).ToList();

        codes.Should().OnlyHaveUniqueItems();
    }

    [Fact]
    public void ErrorCodes_AreUnique_AndFollowTheNamespaceDotSnakeCaseShape()
    {
        AuthErrorCodes.All.Should().OnlyHaveUniqueItems().And.NotBeEmpty();
        AuthErrorCodes.All.Should().OnlyContain(code => System.Text.RegularExpressions.Regex.IsMatch(code, "^(auth|users)\\.[a-z_]+$"));
    }

    [Fact]
    public void SecurityDocument_ListsEveryErrorCode()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "docs", "security.md")))
        {
            directory = directory.Parent;
        }

        directory.Should().NotBeNull();
        var text = File.ReadAllText(Path.Combine(directory!.FullName, "docs", "security.md"));
        foreach (var code in AuthErrorCodes.All)
        {
            text.Should().Contain($"`{code}`");
        }
    }
}
