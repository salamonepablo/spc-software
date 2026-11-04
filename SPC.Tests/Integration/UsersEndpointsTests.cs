using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SPC.API.Data;
using SPC.API.Services.Security;
using SPC.Shared.Models;
using SPC.Shared.Security;
using SPC.Tests.Infrastructure;

namespace SPC.Tests.Integration;

/// <summary>
/// Admin user management through HTTP (S3, S4). Requests without a bearer token run as the header test Admin
/// (not a stored user); self-protection cases use real JWT tokens from /api/auth/login.
/// </summary>
public class UsersEndpointsTests : IClassFixture<UsersEndpointsTests.UsersApiFactory>
{
    internal const string Password = "Compliant1234";
    internal const string NewPassword = "Renewed567890";
    internal const string LastAdminError = "Debe quedar al menos un administrador activo";

    private readonly UsersApiFactory _factory;
    private readonly HttpClient _client;

    public UsersEndpointsTests(UsersApiFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    /// <summary>High login rate limit: these tests log in many times from the same test IP.</summary>
    public class UsersApiFactory : SPCWebApplicationFactory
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

    internal static async Task SeedAsync(SPCWebApplicationFactory factory)
    {
        using var scope = factory.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<IRoleSeeder>().SeedAsync();
        var db = scope.ServiceProvider.GetRequiredService<SPCDbContext>();
        if (!db.SalesReps.Any(s => s.Id == 501))
        {
            db.SalesReps.AddRange(
                new SalesRep { Id = 501, EmployeeCode = "V501", FirstName = "Active", IsActive = true },
                new SalesRep { Id = 502, EmployeeCode = "V502", FirstName = "Inactive", IsActive = false });
            await db.SaveChangesAsync();
        }
    }

    internal static HttpRequestMessage AsHeaderUser(HttpMethod method, string url, object? body = null, string? role = null,
        bool anonymous = false, bool mustChangePassword = false)
    {
        var request = new HttpRequestMessage(method, url);
        if (role is not null)
        {
            request.Headers.Add(TestAuthenticationHandler.RoleHeader, role);
        }
        if (anonymous)
        {
            request.Headers.Add(TestAuthenticationHandler.AnonymousHeader, "true");
        }
        if (mustChangePassword)
        {
            request.Headers.Add(TestAuthenticationHandler.MustChangePasswordHeader, "true");
        }
        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }
        else if (method != HttpMethod.Get)
        {
            request.Content = JsonContent.Create(new { });
        }
        return request;
    }

    internal static HttpRequestMessage AsBearer(HttpMethod method, string url, string accessToken, object? body = null)
    {
        var request = new HttpRequestMessage(method, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }
        else if (method != HttpMethod.Get)
        {
            request.Content = JsonContent.Create(new { });
        }
        return request;
    }

    private Task<HttpResponseMessage> AdminAsync(HttpMethod method, string url, object? body = null) =>
        _client.SendAsync(AsHeaderUser(method, url, body));

    internal static async Task<JsonElement> CreateUserAsync(HttpClient client, string userName, string role,
        int? salesRepId = null, string password = Password)
    {
        var response = await client.SendAsync(AsHeaderUser(HttpMethod.Post, "/api/users",
            new { userName, displayName = $"Display {userName}", role, initialPassword = password, salesRepId }));
        response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private async Task<JsonElement> CreateUserAsync(string userName, string role = Roles.Ventas, int? salesRepId = null)
    {
        await SeedAsync(_factory);
        return await CreateUserAsync(_client, userName, role, salesRepId);
    }

    internal static Task<HttpResponseMessage> LoginAsync(HttpClient client, string userName, string password = Password,
        string? deviceToken = null) =>
        client.PostAsJsonAsync("/api/auth/login", new { userName, password, deviceToken });

    internal static async Task<JsonElement> LoginOkAsync(HttpClient client, string userName, string password = Password,
        string? deviceToken = null)
    {
        var response = await LoginAsync(client, userName, password, deviceToken);
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    /// <summary>Logs in a freshly created user and changes the initial password; returns the usable token pair.</summary>
    internal static async Task<JsonElement> LoginWithChangedPasswordAsync(HttpClient client, string userName)
    {
        var first = await LoginOkAsync(client, userName);
        first.GetProperty("mustChangePassword").GetBoolean().Should().BeTrue();
        var change = await client.SendAsync(AsBearer(HttpMethod.Post, "/api/auth/change-password",
            first.GetProperty("accessToken").GetString()!, new { currentPassword = Password, newPassword = NewPassword }));
        change.StatusCode.Should().Be(HttpStatusCode.OK, await change.Content.ReadAsStringAsync());
        return await change.Content.ReadFromJsonAsync<JsonElement>();
    }

    private async Task<JsonElement> GetUserAsync(string id)
    {
        var response = await AdminAsync(HttpMethod.Get, $"/api/users/{id}");
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private async Task<string> ListSnapshotAsync()
    {
        var response = await AdminAsync(HttpMethod.Get, "/api/users");
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return await response.Content.ReadAsStringAsync();
    }

    private async Task<int> UserCountAsync()
    {
        var response = await AdminAsync(HttpMethod.Get, "/api/users");
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetArrayLength();
    }

    internal static async Task<string> ErrorOf(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("error").GetString()!;

    private static IReadOnlyList<string?> RolesOf(JsonElement user) =>
        user.GetProperty("roles").EnumerateArray().Select(r => r.GetString()).ToList();

    private Task<HttpResponseMessage> RefreshAsync(string refreshToken) =>
        _client.PostAsJsonAsync("/api/auth/refresh", new { refreshToken });

    private async Task<string> EnableTwoFactorAsync(string accessToken)
    {
        var setup = await _client.SendAsync(AsBearer(HttpMethod.Post, "/api/auth/2fa/setup", accessToken));
        setup.StatusCode.Should().Be(HttpStatusCode.OK, await setup.Content.ReadAsStringAsync());
        var key = (await setup.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("sharedKey").GetString()!;
        var enable = await _client.SendAsync(AsBearer(HttpMethod.Post, "/api/auth/2fa/enable", accessToken,
            new { code = TotpTestHelper.ComputeCode(key) }));
        enable.StatusCode.Should().Be(HttpStatusCode.OK, await enable.Content.ReadAsStringAsync());
        return key;
    }

    // ---------- list / get / create ----------

    [Fact]
    public async Task Create_ReturnsCreated_WithMustChangePassword_AndIsListed()
    {
        await SeedAsync(_factory);

        var response = await AdminAsync(HttpMethod.Post, "/api/users",
            new { userName = "create.ok", displayName = "Create Ok", role = Roles.Ventas, initialPassword = Password, salesRepId = 501 });

        response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        var created = await response.Content.ReadFromJsonAsync<JsonElement>();
        var id = created.GetProperty("id").GetString()!;
        response.Headers.Location!.ToString().Should().Be($"/api/users/{id}");
        created.GetProperty("userName").GetString().Should().Be("create.ok");
        created.GetProperty("displayName").GetString().Should().Be("Create Ok");
        RolesOf(created).Should().Equal(Roles.Ventas);
        created.GetProperty("isActive").GetBoolean().Should().BeTrue();
        created.GetProperty("twoFactorEnabled").GetBoolean().Should().BeFalse();
        created.GetProperty("mustChangePassword").GetBoolean().Should().BeTrue();
        created.GetProperty("lockedOutUntilUtc").ValueKind.Should().Be(JsonValueKind.Null);
        created.GetProperty("salesRepId").GetInt32().Should().Be(501);
        created.GetProperty("createdAtUtc").GetDateTime().Should().BeCloseTo(DateTime.UtcNow, TimeSpan.FromMinutes(1));

        var fetched = await GetUserAsync(id);
        fetched.GetProperty("userName").GetString().Should().Be("create.ok");

        var list = await (await AdminAsync(HttpMethod.Get, "/api/users")).Content.ReadFromJsonAsync<JsonElement>();
        list.EnumerateArray().Should().Contain(u => u.GetProperty("id").GetString() == id);

        var login = await LoginOkAsync(_client, "create.ok");
        login.GetProperty("mustChangePassword").GetBoolean().Should().BeTrue();
        login.GetProperty("user").GetProperty("roles").EnumerateArray().Select(r => r.GetString()).Should().Equal(Roles.Ventas);
    }

    [Fact]
    public async Task Create_WithoutSalesRep_StoresNull()
    {
        var created = await CreateUserAsync("create.norep", Roles.Consulta);

        created.GetProperty("salesRepId").ValueKind.Should().Be(JsonValueKind.Null);
        RolesOf(created).Should().Equal(Roles.Consulta);
    }

    [Fact]
    public async Task Get_UnknownId_Returns404()
    {
        var response = await AdminAsync(HttpMethod.Get, "/api/users/no-such-user");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    public static TheoryData<string, string> InvalidCreateRequests => new()
    {
        { "bad role", "Rol inválido" },
        { "no role", "Rol inválido" },
        { "duplicate", "El usuario ya existe" },
        { "duplicate other case", "El usuario ya existe" },
        { "unknown sales rep", "Vendedor no encontrado" },
        { "inactive sales rep", "Vendedor no encontrado" }
    };

    [Theory]
    [MemberData(nameof(InvalidCreateRequests))]
    public async Task Create_Invalid_Returns400_AndLeavesUserCountUnchanged(string scenario, string expectedError)
    {
        await EnsureUserAsync("dup.user", Roles.Ventas);
        var body = scenario switch
        {
            "bad role" => new { userName = "invalid.role", displayName = "X", role = "SuperUser", initialPassword = Password, salesRepId = (int?)null },
            "no role" => new { userName = "invalid.norole", displayName = "X", role = "", initialPassword = Password, salesRepId = (int?)null },
            "duplicate" => new { userName = "dup.user", displayName = "X", role = Roles.Ventas, initialPassword = Password, salesRepId = (int?)null },
            "duplicate other case" => new { userName = "DUP.USER", displayName = "X", role = Roles.Ventas, initialPassword = Password, salesRepId = (int?)null },
            "unknown sales rep" => new { userName = "invalid.rep", displayName = "X", role = Roles.Ventas, initialPassword = Password, salesRepId = (int?)999999 },
            _ => new { userName = "invalid.inactiverep", displayName = "X", role = Roles.Ventas, initialPassword = Password, salesRepId = (int?)502 }
        };
        var before = await UserCountAsync();

        var response = await AdminAsync(HttpMethod.Post, "/api/users", body);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest, scenario);
        (await ErrorOf(response)).Should().Be(expectedError);
        (await UserCountAsync()).Should().Be(before);
    }

    [Fact]
    public async Task Create_WeakPassword_Returns400WithSpanishErrors_AndLeavesUserCountUnchanged()
    {
        await SeedAsync(_factory);
        var before = await UserCountAsync();

        var response = await AdminAsync(HttpMethod.Post, "/api/users",
            new { userName = "weak.pwd", displayName = "Weak", role = Roles.Ventas, initialPassword = "short" });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        json.GetProperty("error").GetString().Should().Be("La contraseña no cumple la política");
        var errors = json.GetProperty("errors").EnumerateArray().Select(e => e.GetString()).ToList();
        errors.Should().Contain("La contraseña debe tener al menos 12 caracteres.");
        errors.Should().Contain("La contraseña debe contener al menos una mayúscula.");
        errors.Should().Contain("La contraseña debe contener al menos un número.");
        (await UserCountAsync()).Should().Be(before);
        (await LoginAsync(_client, "weak.pwd", "short")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    // ---------- update ----------

    [Fact]
    public async Task Update_ChangesDisplayNameRoleAndSalesRep_AndRevokesRefreshTokens()
    {
        var created = await CreateUserAsync("update.role");
        var id = created.GetProperty("id").GetString()!;
        var session = await LoginWithChangedPasswordAsync(_client, "update.role");

        var response = await AdminAsync(HttpMethod.Put, $"/api/users/{id}",
            new { displayName = "Updated Name", role = Roles.Consulta, salesRepId = 501 });

        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        var fetched = await GetUserAsync(id);
        fetched.GetProperty("displayName").GetString().Should().Be("Updated Name");
        RolesOf(fetched).Should().Equal(Roles.Consulta);
        fetched.GetProperty("salesRepId").GetInt32().Should().Be(501);

        (await RefreshAsync(session.GetProperty("refreshToken").GetString()!)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        var relogin = await LoginOkAsync(_client, "update.role", NewPassword);
        relogin.GetProperty("user").GetProperty("roles").EnumerateArray().Select(r => r.GetString()).Should().Equal(Roles.Consulta);
        var write = await _client.SendAsync(AsBearer(HttpMethod.Post, "/api/clientes", relogin.GetProperty("accessToken").GetString()!,
            new { companyName = "Not allowed", cuit = "30-11111111-1", taxConditionId = 1 }));
        write.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Update_ClearsSalesRep_WhenNull()
    {
        var created = await CreateUserAsync("update.clearrep", salesRepId: 501);
        var id = created.GetProperty("id").GetString()!;

        var response = await AdminAsync(HttpMethod.Put, $"/api/users/{id}",
            new { displayName = "Clear Rep", role = Roles.Ventas, salesRepId = (int?)null });

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await GetUserAsync(id)).GetProperty("salesRepId").ValueKind.Should().Be(JsonValueKind.Null);
    }

    [Theory]
    [InlineData("SuperUser", null, "Rol inválido")]
    [InlineData(Roles.Ventas, 999999, "Vendedor no encontrado")]
    public async Task Update_Invalid_Returns400_AndLeavesUserUnchanged(string role, int? salesRepId, string expectedError)
    {
        var created = await CreateUserAsync($"update.invalid.{expectedError.Length}");
        var id = created.GetProperty("id").GetString()!;
        var before = await ListSnapshotAsync();

        var response = await AdminAsync(HttpMethod.Put, $"/api/users/{id}", new { displayName = "Changed", role, salesRepId });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ErrorOf(response)).Should().Be(expectedError);
        (await ListSnapshotAsync()).Should().Be(before);
    }

    [Fact]
    public async Task Actions_OnUnknownUser_Return404()
    {
        foreach (var (method, url, body) in new (HttpMethod, string, object?)[]
                 {
                     (HttpMethod.Put, "/api/users/no-such-user", new { displayName = "X", role = Roles.Ventas }),
                     (HttpMethod.Post, "/api/users/no-such-user/disable", null),
                     (HttpMethod.Post, "/api/users/no-such-user/enable", null),
                     (HttpMethod.Post, "/api/users/no-such-user/reset-password", new { newPassword = NewPassword }),
                     (HttpMethod.Post, "/api/users/no-such-user/reset-2fa", null),
                     (HttpMethod.Post, "/api/users/no-such-user/unlock", null)
                 })
        {
            var response = await AdminAsync(method, url, body);
            response.StatusCode.Should().Be(HttpStatusCode.NotFound, $"{method} {url}");
        }
    }

    // ---------- disable / enable ----------

    [Fact]
    public async Task Disable_BlocksLogin_AndRevokesRefreshTokens_EnableRestoresLogin()
    {
        var created = await CreateUserAsync("disable.user");
        var id = created.GetProperty("id").GetString()!;
        var session = await LoginWithChangedPasswordAsync(_client, "disable.user");

        var disable = await AdminAsync(HttpMethod.Post, $"/api/users/{id}/disable");

        disable.StatusCode.Should().Be(HttpStatusCode.OK, await disable.Content.ReadAsStringAsync());
        (await GetUserAsync(id)).GetProperty("isActive").GetBoolean().Should().BeFalse();
        (await LoginAsync(_client, "disable.user", NewPassword)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await RefreshAsync(session.GetProperty("refreshToken").GetString()!)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        var enable = await AdminAsync(HttpMethod.Post, $"/api/users/{id}/enable");

        enable.StatusCode.Should().Be(HttpStatusCode.OK);
        (await GetUserAsync(id)).GetProperty("isActive").GetBoolean().Should().BeTrue();
        (await RefreshAsync(session.GetProperty("refreshToken").GetString()!)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        await LoginOkAsync(_client, "disable.user", NewPassword);
    }

    [Fact]
    public async Task Disable_RevokesRememberedDevices()
    {
        var created = await CreateUserAsync("disable.device");
        var id = created.GetProperty("id").GetString()!;
        var session = await LoginWithChangedPasswordAsync(_client, "disable.device");
        var key = await EnableTwoFactorAsync(session.GetProperty("accessToken").GetString()!);
        var challenge = (await LoginOkAsync(_client, "disable.device", NewPassword)).GetProperty("twoFactorToken").GetString()!;
        var verified = await _client.PostAsJsonAsync("/api/auth/login/2fa",
            new { twoFactorToken = challenge, code = TotpTestHelper.ComputeCode(key), rememberDevice = true });
        var deviceToken = (await verified.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("deviceToken").GetString()!;

        (await AdminAsync(HttpMethod.Post, $"/api/users/{id}/disable")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await AdminAsync(HttpMethod.Post, $"/api/users/{id}/enable")).StatusCode.Should().Be(HttpStatusCode.OK);

        var next = await LoginOkAsync(_client, "disable.device", NewPassword, deviceToken);
        next.GetProperty("requiresTwoFactor").GetBoolean().Should().BeTrue();
    }

    // ---------- reset password ----------

    [Fact]
    public async Task ResetPassword_SetsPassword_ForcesChange_Unlocks_AndRevokesRefreshTokens()
    {
        var created = await CreateUserAsync("reset.pwd");
        var id = created.GetProperty("id").GetString()!;
        var session = await LoginWithChangedPasswordAsync(_client, "reset.pwd");
        for (var i = 0; i < 5; i++)
        {
            await LoginAsync(_client, "reset.pwd", "WrongPassword99");
        }
        (await GetUserAsync(id)).GetProperty("lockedOutUntilUtc").ValueKind.Should().NotBe(JsonValueKind.Null);

        var reset = await AdminAsync(HttpMethod.Post, $"/api/users/{id}/reset-password", new { newPassword = "AdminReset12345" });

        reset.StatusCode.Should().Be(HttpStatusCode.OK, await reset.Content.ReadAsStringAsync());
        var fetched = await GetUserAsync(id);
        fetched.GetProperty("mustChangePassword").GetBoolean().Should().BeTrue();
        fetched.GetProperty("lockedOutUntilUtc").ValueKind.Should().Be(JsonValueKind.Null);
        (await RefreshAsync(session.GetProperty("refreshToken").GetString()!)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await LoginAsync(_client, "reset.pwd", NewPassword)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        var login = await LoginOkAsync(_client, "reset.pwd", "AdminReset12345");
        login.GetProperty("mustChangePassword").GetBoolean().Should().BeTrue();
        var business = await _client.SendAsync(AsBearer(HttpMethod.Get, "/api/clientes/all", login.GetProperty("accessToken").GetString()!));
        business.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task ResetPassword_WeakPassword_Returns400_AndKeepsOldPassword()
    {
        var created = await CreateUserAsync("reset.weak");
        var id = created.GetProperty("id").GetString()!;
        var before = await ListSnapshotAsync();

        var response = await AdminAsync(HttpMethod.Post, $"/api/users/{id}/reset-password", new { newPassword = "weak" });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ErrorOf(response)).Should().Be("La contraseña no cumple la política");
        (await ListSnapshotAsync()).Should().Be(before);
        await LoginOkAsync(_client, "reset.weak");
    }

    // ---------- reset 2FA / unlock ----------

    [Fact]
    public async Task ResetTwoFactor_DisablesTwoFactor_RevokesDevicesAndRefreshTokens()
    {
        var created = await CreateUserAsync("reset.tfa");
        var id = created.GetProperty("id").GetString()!;
        var session = await LoginWithChangedPasswordAsync(_client, "reset.tfa");
        var key = await EnableTwoFactorAsync(session.GetProperty("accessToken").GetString()!);
        var challenge = (await LoginOkAsync(_client, "reset.tfa", NewPassword)).GetProperty("twoFactorToken").GetString()!;
        var verified = await _client.PostAsJsonAsync("/api/auth/login/2fa",
            new { twoFactorToken = challenge, code = TotpTestHelper.ComputeCode(key), rememberDevice = true });
        var verifiedJson = await verified.Content.ReadFromJsonAsync<JsonElement>();
        var deviceToken = verifiedJson.GetProperty("deviceToken").GetString()!;
        (await GetUserAsync(id)).GetProperty("twoFactorEnabled").GetBoolean().Should().BeTrue();

        var reset = await AdminAsync(HttpMethod.Post, $"/api/users/{id}/reset-2fa");

        reset.StatusCode.Should().Be(HttpStatusCode.OK, await reset.Content.ReadAsStringAsync());
        (await GetUserAsync(id)).GetProperty("twoFactorEnabled").GetBoolean().Should().BeFalse();
        (await RefreshAsync(verifiedJson.GetProperty("refreshToken").GetString()!)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        var noTwoFactor = await LoginOkAsync(_client, "reset.tfa", NewPassword);
        noTwoFactor.GetProperty("requiresTwoFactor").GetBoolean().Should().BeFalse();
        noTwoFactor.GetProperty("accessToken").GetString().Should().NotBeNullOrWhiteSpace();

        // Re-enrolled 2FA: the device remembered before the reset no longer skips the second factor.
        await EnableTwoFactorAsync(noTwoFactor.GetProperty("accessToken").GetString()!);
        var withOldDevice = await LoginOkAsync(_client, "reset.tfa", NewPassword, deviceToken);
        withOldDevice.GetProperty("requiresTwoFactor").GetBoolean().Should().BeTrue();
    }

    [Fact]
    public async Task Unlock_ClearsLockout_AndLoginWorks()
    {
        var created = await CreateUserAsync("unlock.user");
        var id = created.GetProperty("id").GetString()!;
        for (var i = 0; i < 5; i++)
        {
            await LoginAsync(_client, "unlock.user", "WrongPassword99");
        }
        var locked = await GetUserAsync(id);
        locked.GetProperty("lockedOutUntilUtc").GetDateTime().Should().BeAfter(DateTime.UtcNow);
        (await LoginAsync(_client, "unlock.user")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        var unlock = await AdminAsync(HttpMethod.Post, $"/api/users/{id}/unlock");

        unlock.StatusCode.Should().Be(HttpStatusCode.OK);
        (await GetUserAsync(id)).GetProperty("lockedOutUntilUtc").ValueKind.Should().Be(JsonValueKind.Null);
        await LoginOkAsync(_client, "unlock.user");
    }

    // ---------- authorization ----------

    public static TheoryData<string, string, string> ForbiddenRequests()
    {
        var data = new TheoryData<string, string, string>();
        foreach (var role in new[] { Roles.Ventas, Roles.Consulta })
        {
            foreach (var (method, url) in UserRoutes)
            {
                data.Add(role, method, url);
            }
        }
        return data;
    }

    public static readonly (string Method, string Url)[] UserRoutes =
    [
        ("GET", "/api/users"),
        ("GET", "/api/users/{id}"),
        ("POST", "/api/users"),
        ("PUT", "/api/users/{id}"),
        ("POST", "/api/users/{id}/disable"),
        ("POST", "/api/users/{id}/enable"),
        ("POST", "/api/users/{id}/reset-password"),
        ("POST", "/api/users/{id}/reset-2fa"),
        ("POST", "/api/users/{id}/unlock")
    ];

    public static TheoryData<string, string> AllUserRoutes()
    {
        var data = new TheoryData<string, string>();
        foreach (var (method, url) in UserRoutes)
        {
            data.Add(method, url);
        }
        return data;
    }

    private static object? ValidBody(string method, string url) => (method, url) switch
    {
        ("POST", "/api/users") => new { userName = $"forbidden.{Guid.NewGuid():N}", displayName = "F", role = Roles.Admin, initialPassword = Password },
        ("PUT", _) => new { displayName = "Forbidden change", role = Roles.Admin },
        (_, var u) when u.EndsWith("reset-password") => new { newPassword = "Forbidden12345" },
        _ => null
    };

    private Task<string> TargetIdAsync() => EnsureUserAsync("forbidden.target", Roles.Consulta);

    /// <summary>Creates the user once per fixture (theories share the host) and returns its id.</summary>
    private async Task<string> EnsureUserAsync(string userName, string role)
    {
        await SeedAsync(_factory);
        var list = await (await AdminAsync(HttpMethod.Get, "/api/users")).Content.ReadFromJsonAsync<JsonElement>();
        var existing = list.EnumerateArray().FirstOrDefault(u => u.GetProperty("userName").GetString() == userName);
        return existing.ValueKind == JsonValueKind.Object
            ? existing.GetProperty("id").GetString()!
            : (await CreateUserAsync(_client, userName, role)).GetProperty("id").GetString()!;
    }

    [Theory]
    [MemberData(nameof(ForbiddenRequests))]
    public async Task NonAdmin_Returns403_AndLeavesUsersUnchanged(string role, string method, string template)
    {
        var url = template.Replace("{id}", await TargetIdAsync());
        var before = await ListSnapshotAsync();

        var response = await _client.SendAsync(AsHeaderUser(new HttpMethod(method), url, ValidBody(method, template), role));

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden, $"{role} {method} {url}");
        (await ListSnapshotAsync()).Should().Be(before);
    }

    [Theory]
    [MemberData(nameof(AllUserRoutes))]
    public async Task Anonymous_Returns401_AndLeavesUsersUnchanged(string method, string template)
    {
        var url = template.Replace("{id}", await TargetIdAsync());
        var before = await ListSnapshotAsync();

        var response = await _client.SendAsync(AsHeaderUser(new HttpMethod(method), url, ValidBody(method, template), anonymous: true));

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized, $"{method} {url}");
        (await ListSnapshotAsync()).Should().Be(before);
    }

    [Theory]
    [InlineData("GET", "/api/users")]
    [InlineData("POST", "/api/users")]
    public async Task AdminMustChangePassword_Returns403(string method, string url)
    {
        await SeedAsync(_factory);
        var before = await UserCountAsync();

        var response = await _client.SendAsync(AsHeaderUser(new HttpMethod(method), url, ValidBody(method, url), mustChangePassword: true));

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await UserCountAsync()).Should().Be(before);
    }

    [Fact]
    public async Task VentasBearerToken_Returns403()
    {
        await CreateUserAsync("bearer.ventas");
        var session = await LoginWithChangedPasswordAsync(_client, "bearer.ventas");

        var response = await _client.SendAsync(AsBearer(HttpMethod.Get, "/api/users", session.GetProperty("accessToken").GetString()!));

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }
}

/// <summary>
/// Self-protection and last-active-admin rules. Each test gets its own host so the number of admins is known.
/// </summary>
public class UserManagementAdminSafetyTests : IDisposable
{
    private readonly UsersEndpointsTests.UsersApiFactory _factory = new();
    private readonly HttpClient _client;

    public UserManagementAdminSafetyTests()
    {
        _client = _factory.CreateClient();
    }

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

    private async Task<JsonElement> GetAsync(string id) =>
        await (await _client.SendAsync(UsersEndpointsTests.AsHeaderUser(HttpMethod.Get, $"/api/users/{id}")))
            .Content.ReadFromJsonAsync<JsonElement>();

    [Fact]
    public async Task Admin_CannotDisableSelf()
    {
        var (id, token) = await CreateAdminSessionAsync("self.disable");
        await CreateAdminSessionAsync("other.admin");

        var response = await _client.SendAsync(UsersEndpointsTests.AsBearer(HttpMethod.Post, $"/api/users/{id}/disable", token));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await UsersEndpointsTests.ErrorOf(response)).Should().Be("No puede desactivar su propio usuario");
        (await GetAsync(id)).GetProperty("isActive").GetBoolean().Should().BeTrue();
    }

    [Fact]
    public async Task Admin_CannotDemoteSelf_ButCanUpdateOwnDisplayName()
    {
        var (id, token) = await CreateAdminSessionAsync("self.demote");
        await CreateAdminSessionAsync("other.admin");

        var demote = await _client.SendAsync(UsersEndpointsTests.AsBearer(HttpMethod.Put, $"/api/users/{id}", token,
            new { displayName = "Self", role = Roles.Ventas }));

        demote.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await UsersEndpointsTests.ErrorOf(demote)).Should().Be("No puede quitarse el rol de administrador");
        var unchanged = await GetAsync(id);
        unchanged.GetProperty("roles").EnumerateArray().Select(r => r.GetString()).Should().Equal(Roles.Admin);
        unchanged.GetProperty("displayName").GetString().Should().Be("Display self.demote");

        var rename = await _client.SendAsync(UsersEndpointsTests.AsBearer(HttpMethod.Put, $"/api/users/{id}", token,
            new { displayName = "Renamed Admin", role = Roles.Admin }));

        rename.StatusCode.Should().Be(HttpStatusCode.OK, await rename.Content.ReadAsStringAsync());
        (await GetAsync(id)).GetProperty("displayName").GetString().Should().Be("Renamed Admin");
    }

    [Fact]
    public async Task DisablingTheLastActiveAdmin_Returns400_AndKeepsItActive()
    {
        var (id, _) = await CreateAdminSessionAsync("last.admin");

        var response = await _client.SendAsync(UsersEndpointsTests.AsHeaderUser(HttpMethod.Post, $"/api/users/{id}/disable"));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await UsersEndpointsTests.ErrorOf(response)).Should().Be(UsersEndpointsTests.LastAdminError);
        (await GetAsync(id)).GetProperty("isActive").GetBoolean().Should().BeTrue();
    }

    [Fact]
    public async Task DemotingTheLastActiveAdmin_Returns400_AndKeepsRole()
    {
        var (id, _) = await CreateAdminSessionAsync("last.demote");

        var response = await _client.SendAsync(UsersEndpointsTests.AsHeaderUser(HttpMethod.Put, $"/api/users/{id}",
            new { displayName = "Demoted", role = Roles.Consulta }));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await UsersEndpointsTests.ErrorOf(response)).Should().Be(UsersEndpointsTests.LastAdminError);
        (await GetAsync(id)).GetProperty("roles").EnumerateArray().Select(r => r.GetString()).Should().Equal(Roles.Admin);
    }

    [Fact]
    public async Task InactiveAdminsDoNotCount_TowardsTheLastActiveAdmin()
    {
        var (first, _) = await CreateAdminSessionAsync("first.admin");
        var (second, _) = await CreateAdminSessionAsync("second.admin");

        var disableFirst = await _client.SendAsync(UsersEndpointsTests.AsHeaderUser(HttpMethod.Post, $"/api/users/{first}/disable"));
        disableFirst.StatusCode.Should().Be(HttpStatusCode.OK, await disableFirst.Content.ReadAsStringAsync());

        var disableSecond = await _client.SendAsync(UsersEndpointsTests.AsHeaderUser(HttpMethod.Post, $"/api/users/{second}/disable"));

        disableSecond.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await UsersEndpointsTests.ErrorOf(disableSecond)).Should().Be(UsersEndpointsTests.LastAdminError);
        (await GetAsync(second)).GetProperty("isActive").GetBoolean().Should().BeTrue();
    }

    [Fact]
    public async Task WithAnotherActiveAdmin_AdminCanBeDemoted()
    {
        var (first, _) = await CreateAdminSessionAsync("demote.first");
        await CreateAdminSessionAsync("demote.second");

        var response = await _client.SendAsync(UsersEndpointsTests.AsHeaderUser(HttpMethod.Put, $"/api/users/{first}",
            new { displayName = "Now Ventas", role = Roles.Ventas }));

        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        (await GetAsync(first)).GetProperty("roles").EnumerateArray().Select(r => r.GetString()).Should().Equal(Roles.Ventas);
    }
}
