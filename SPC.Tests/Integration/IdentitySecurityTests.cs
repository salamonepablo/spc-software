using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SPC.API.Data.Identity;
using SPC.API.Services.Security;
using SPC.Shared.Security;
using SPC.Tests.Infrastructure;

namespace SPC.Tests.Integration;

/// <summary>
/// Identity persistence, role seeding, password/lockout policy and first-admin bootstrap (S2, S4, S8).
/// Each test uses its own factory so the identity store starts empty.
/// </summary>
public class IdentitySecurityTests
{
    private const string CompliantPassword = "Compliant1234";

    private static WebApplicationFactory<Program> CreateFactory(IDictionary<string, string?>? settings = null)
    {
        var factory = new SPCWebApplicationFactory();
        if (settings is null)
        {
            return factory;
        }

        return factory.WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(settings)));
    }

    private static Dictionary<string, string?> BootstrapSettings() => new()
    {
        ["Security:Bootstrap:AdminUserName"] = "admin",
        ["Security:Bootstrap:AdminPassword"] = "InitialAdmin2026"
    };

    [Fact]
    public async Task RoleSeeder_CreatesThreeRoles_AndIsIdempotent()
    {
        using var factory = CreateFactory();
        using var scope = factory.Services.CreateScope();
        var seeder = scope.ServiceProvider.GetRequiredService<IRoleSeeder>();
        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();

        await seeder.SeedAsync();
        await seeder.SeedAsync();

        roleManager.Roles.Select(r => r.Name).ToList()
            .Should().BeEquivalentTo(new[] { Roles.Admin, Roles.Ventas, Roles.Consulta });
    }

    [Fact]
    public async Task Bootstrap_WithConfigAndNoUsers_CreatesAdminThatMustChangePassword()
    {
        using var factory = CreateFactory(BootstrapSettings());
        using var scope = factory.Services.CreateScope();
        var bootstrap = scope.ServiceProvider.GetRequiredService<IAdminBootstrapService>();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

        var result = await bootstrap.BootstrapAsync();

        result.Should().Be(AdminBootstrapResult.Created);
        userManager.Users.Count().Should().Be(1);
        var admin = await userManager.FindByNameAsync("admin");
        admin.Should().NotBeNull();
        admin!.MustChangePassword.Should().BeTrue();
        admin.IsActive.Should().BeTrue();
        (await userManager.IsInRoleAsync(admin, Roles.Admin)).Should().BeTrue();
        (await userManager.CheckPasswordAsync(admin, "InitialAdmin2026")).Should().BeTrue();
    }

    [Fact]
    public async Task Bootstrap_WhenAUserExists_DoesNothing()
    {
        using var factory = CreateFactory(BootstrapSettings());
        using var scope = factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var existing = new ApplicationUser { UserName = "existing", DisplayName = "Existing" };
        (await userManager.CreateAsync(existing, CompliantPassword)).Succeeded.Should().BeTrue();
        var bootstrap = scope.ServiceProvider.GetRequiredService<IAdminBootstrapService>();

        var result = await bootstrap.BootstrapAsync();

        result.Should().Be(AdminBootstrapResult.SkippedUsersExist);
        userManager.Users.Count().Should().Be(1);
        (await userManager.FindByNameAsync("admin")).Should().BeNull();
    }

    [Fact]
    public async Task Bootstrap_WithoutConfig_CreatesNothing()
    {
        using var factory = CreateFactory();
        using var scope = factory.Services.CreateScope();
        var bootstrap = scope.ServiceProvider.GetRequiredService<IAdminBootstrapService>();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

        var result = await bootstrap.BootstrapAsync();

        result.Should().Be(AdminBootstrapResult.SkippedNotConfigured);
        userManager.Users.Count().Should().Be(0);
    }

    [Theory]
    [InlineData("short1A")]
    [InlineData("alllowercase12")]
    public async Task PasswordPolicy_RejectsWeakPasswords(string password)
    {
        using var factory = CreateFactory();
        using var scope = factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

        var result = await userManager.CreateAsync(new ApplicationUser { UserName = "weak", DisplayName = "Weak" }, password);

        result.Succeeded.Should().BeFalse();
        userManager.Users.Count().Should().Be(0);
    }

    [Fact]
    public async Task PasswordPolicy_AcceptsCompliantPassword()
    {
        using var factory = CreateFactory();
        using var scope = factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

        var result = await userManager.CreateAsync(new ApplicationUser { UserName = "strong", DisplayName = "Strong" }, CompliantPassword);

        result.Succeeded.Should().BeTrue();
        userManager.Users.Count().Should().Be(1);
    }

    [Fact]
    public async Task Lockout_AfterFiveFailedAttempts_LocksUserForFifteenMinutes()
    {
        using var factory = CreateFactory();
        using var scope = factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = new ApplicationUser { UserName = "locky", DisplayName = "Locky" };
        (await userManager.CreateAsync(user, CompliantPassword)).Succeeded.Should().BeTrue();

        for (var attempt = 1; attempt <= 4; attempt++)
        {
            await userManager.AccessFailedAsync(user);
        }
        (await userManager.IsLockedOutAsync(user)).Should().BeFalse();

        await userManager.AccessFailedAsync(user);

        (await userManager.IsLockedOutAsync(user)).Should().BeTrue();
        var lockoutEnd = await userManager.GetLockoutEndDateAsync(user);
        lockoutEnd.Should().NotBeNull();
        lockoutEnd!.Value.Should().BeCloseTo(DateTimeOffset.UtcNow.AddMinutes(15), TimeSpan.FromMinutes(1));
    }

    [Fact]
    public async Task AuthenticatorTokenProvider_IsAvailableForTwoFactor()
    {
        using var factory = CreateFactory();
        using var scope = factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = new ApplicationUser { UserName = "totp", DisplayName = "Totp" };
        (await userManager.CreateAsync(user, CompliantPassword)).Succeeded.Should().BeTrue();

        await userManager.ResetAuthenticatorKeyAsync(user);

        (await userManager.GetAuthenticatorKeyAsync(user)).Should().NotBeNullOrEmpty();
    }
}
