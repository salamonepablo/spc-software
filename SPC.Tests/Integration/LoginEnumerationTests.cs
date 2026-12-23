using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using SPC.API.Data.Identity;
using SPC.API.Services.Security;
using SPC.Shared.Security;
using SPC.Tests.Infrastructure;

namespace SPC.Tests.Integration;

/// <summary>
/// S2 login must not reveal whether an account exists or is locked (T8d): unknown user, locked user (any password)
/// and wrong password give the same 401 body through POST /api/auth/login, and unknown users still run a password
/// hash verification. Lockout counting (5 attempts / 15 minutes) stays intact.
/// </summary>
public class LoginEnumerationTests : IClassFixture<LoginEnumerationTests.EnumerationApiFactory>
{
    private const string Password = "Compliant1234";
    private const string WrongPassword = "WrongPassword99";
    private const string GenericLoginError = "Usuario o contraseña incorrectos";

    private readonly EnumerationApiFactory _factory;
    private readonly HttpClient _client;

    public LoginEnumerationTests(EnumerationApiFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    public class EnumerationApiFactory : SPCWebApplicationFactory
    {
        public CountingPasswordHasher Hasher { get; } = new();

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Security:RateLimit:LoginPermitLimit"] = "10000"
            }));
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IPasswordHasher<ApplicationUser>>();
                services.AddSingleton<IPasswordHasher<ApplicationUser>>(Hasher);
            });
        }
    }

    /// <summary>Real hasher that counts verifications, so tests can observe hashing work per login.</summary>
    public sealed class CountingPasswordHasher : IPasswordHasher<ApplicationUser>
    {
        private readonly PasswordHasher<ApplicationUser> _inner = new();
        private int _verifications;

        public int Verifications => Volatile.Read(ref _verifications);

        public string HashPassword(ApplicationUser user, string password) => _inner.HashPassword(user, password);

        public PasswordVerificationResult VerifyHashedPassword(ApplicationUser user, string hashedPassword, string providedPassword)
        {
            Interlocked.Increment(ref _verifications);
            return _inner.VerifyHashedPassword(user, hashedPassword, providedPassword);
        }
    }

    private async Task<ApplicationUser> CreateUserAsync(string userName)
    {
        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        await scope.ServiceProvider.GetRequiredService<IRoleSeeder>().SeedAsync();
        var user = new ApplicationUser { UserName = userName, DisplayName = $"Display {userName}" };
        (await userManager.CreateAsync(user, Password)).Succeeded.Should().BeTrue();
        (await userManager.AddToRoleAsync(user, Roles.Ventas)).Succeeded.Should().BeTrue();
        return user;
    }

    private async Task<(int FailedCount, bool LockedOut)> LockStateAsync(string userId)
    {
        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = (await userManager.FindByIdAsync(userId))!;
        return (await userManager.GetAccessFailedCountAsync(user), await userManager.IsLockedOutAsync(user));
    }

    private async Task<(HttpStatusCode Status, string Body)> LoginAsync(string userName, string password)
    {
        var response = await _client.PostAsJsonAsync("/api/auth/login", new { userName, password });
        return (response.StatusCode, await response.Content.ReadAsStringAsync());
    }

    private static void AssertGenericFailure((HttpStatusCode Status, string Body) response)
    {
        response.Status.Should().Be(HttpStatusCode.Unauthorized);
        var json = JsonDocument.Parse(response.Body).RootElement;
        json.GetProperty("error").GetString().Should().Be(GenericLoginError);
    }

    private async Task LockOutAsync(string userName)
    {
        for (var attempt = 1; attempt <= 5; attempt++)
        {
            (await LoginAsync(userName, WrongPassword)).Status.Should().Be(HttpStatusCode.Unauthorized);
        }
    }

    [Fact]
    public async Task UnknownUser_LockedUser_AndWrongPassword_ReturnIdenticalStatusAndBody()
    {
        await CreateUserAsync("enum.wrong");
        var locked = await CreateUserAsync("enum.locked");
        await LockOutAsync("enum.locked");
        (await LockStateAsync(locked.Id)).LockedOut.Should().BeTrue();

        var unknown = await LoginAsync("enum.nobody", Password);
        var wrong = await LoginAsync("enum.wrong", WrongPassword);
        var lockedWrong = await LoginAsync("enum.locked", WrongPassword);
        var lockedCorrect = await LoginAsync("enum.locked", Password);

        AssertGenericFailure(unknown);
        foreach (var response in new[] { wrong, lockedWrong, lockedCorrect })
        {
            response.Status.Should().Be(unknown.Status);
            response.Body.Should().Be(unknown.Body);
        }
    }

    [Fact]
    public async Task FifthWrongPassword_LocksTheAccount_ButAnswersWithTheGenericBody()
    {
        var user = await CreateUserAsync("enum.fifth");

        for (var attempt = 1; attempt <= 5; attempt++)
        {
            AssertGenericFailure(await LoginAsync("enum.fifth", WrongPassword));
        }

        (await LockStateAsync(user.Id)).LockedOut.Should().BeTrue();
    }

    [Fact]
    public async Task LockedUser_WithCorrectPassword_GetsNoToken_AndStaysLocked()
    {
        var user = await CreateUserAsync("enum.lockedok");
        await LockOutAsync("enum.lockedok");

        var response = await LoginAsync("enum.lockedok", Password);

        AssertGenericFailure(response);
        response.Body.Should().NotContain("accessToken").And.NotContain("refreshToken");
        (await LockStateAsync(user.Id)).LockedOut.Should().BeTrue();
    }

    [Fact]
    public async Task UnknownUser_StillPerformsAPasswordHashVerification()
    {
        var before = _factory.Hasher.Verifications;

        AssertGenericFailure(await LoginAsync("enum.ghost", Password));
        (_factory.Hasher.Verifications - before).Should().BeGreaterThanOrEqualTo(1);
    }

    [Fact]
    public async Task LockedUser_StillPerformsAPasswordHashVerification()
    {
        await CreateUserAsync("enum.lockedhash");
        await LockOutAsync("enum.lockedhash");
        var before = _factory.Hasher.Verifications;

        await LoginAsync("enum.lockedhash", WrongPassword);

        (_factory.Hasher.Verifications - before).Should().BeGreaterThanOrEqualTo(1);
    }

    [Fact]
    public async Task WrongPassword_CountsFailedAttempt_AndCorrectPasswordStillLogsIn()
    {
        var user = await CreateUserAsync("enum.count");

        (await LoginAsync("enum.count", WrongPassword)).Status.Should().Be(HttpStatusCode.Unauthorized);
        (await LockStateAsync(user.Id)).FailedCount.Should().Be(1);

        var (status, body) = await LoginAsync("enum.count", Password);
        status.Should().Be(HttpStatusCode.OK);
        body.Should().Contain("accessToken");
        (await LockStateAsync(user.Id)).FailedCount.Should().Be(0);
    }
}
