using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SPC.API.Data.Identity;

namespace SPC.API.Services.Security;

public static class IdentityServiceCollectionExtensions
{
    /// <summary>
    /// Registers Identity (users, roles, token providers) on its own DbContext without cookie authentication.
    /// </summary>
    public static IServiceCollection AddSpcIdentity(
        this IServiceCollection services,
        IConfiguration configuration,
        string? connectionString)
    {
        services.AddDbContext<SPCIdentityDbContext>(options =>
            options.UseSqlServer(connectionString, sql =>
                sql.MigrationsHistoryTable("__EFMigrationsHistory", SPCIdentityDbContext.Schema)));

        services.Configure<IdentitySecurityOptions>(configuration.GetSection(IdentitySecurityOptions.SectionName));
        services.Configure<AdminBootstrapOptions>(configuration.GetSection(AdminBootstrapOptions.SectionName));

        services.AddDataProtection();
        services.AddIdentityCore<ApplicationUser>()
            .AddRoles<IdentityRole>()
            .AddEntityFrameworkStores<SPCIdentityDbContext>()
            .AddDefaultTokenProviders();

        services.AddOptions<IdentityOptions>()
            .Configure<IOptions<IdentitySecurityOptions>>((identity, security) =>
                ApplyPolicy(identity, security.Value));

        services.AddScoped<IRoleSeeder, RoleSeeder>();
        services.AddScoped<IAdminBootstrapService, AdminBootstrapService>();

        return services;
    }

    /// <summary>
    /// Applies Identity migrations, seeds roles and runs the first-admin bootstrap.
    /// </summary>
    public static async Task InitializeSpcIdentityAsync(this IServiceProvider services, CancellationToken cancellationToken = default)
    {
        using var scope = services.CreateScope();
        var identityDb = scope.ServiceProvider.GetRequiredService<SPCIdentityDbContext>();
        await identityDb.Database.MigrateAsync(cancellationToken);

        await scope.ServiceProvider.GetRequiredService<IRoleSeeder>().SeedAsync(cancellationToken);
        await scope.ServiceProvider.GetRequiredService<IAdminBootstrapService>().BootstrapAsync(cancellationToken);
    }

    private static void ApplyPolicy(IdentityOptions identity, IdentitySecurityOptions security)
    {
        identity.Password.RequiredLength = security.PasswordRequiredLength;
        identity.Password.RequireUppercase = security.PasswordRequireUppercase;
        identity.Password.RequireLowercase = security.PasswordRequireLowercase;
        identity.Password.RequireDigit = security.PasswordRequireDigit;
        identity.Password.RequireNonAlphanumeric = security.PasswordRequireNonAlphanumeric;

        identity.Lockout.MaxFailedAccessAttempts = security.LockoutMaxFailedAttempts;
        identity.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(security.LockoutMinutes);
        identity.Lockout.AllowedForNewUsers = true;

        // Accounts are user names; email is optional and not unique.
        identity.User.RequireUniqueEmail = false;
        identity.SignIn.RequireConfirmedEmail = false;
        identity.SignIn.RequireConfirmedAccount = false;
    }
}
