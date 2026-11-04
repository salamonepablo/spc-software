using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SPC.API.Data.Identity;
using SPC.Shared.Security;

namespace SPC.API.Services.Security;

public enum AdminBootstrapResult
{
    Created,
    SkippedUsersExist,
    SkippedNotConfigured
}

public interface IAdminBootstrapService
{
    /// <summary>
    /// Creates the first Admin from configuration when the user store is empty (S8).
    /// </summary>
    Task<AdminBootstrapResult> BootstrapAsync(CancellationToken cancellationToken = default);
}

public class AdminBootstrapService : IAdminBootstrapService
{
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly IRoleSeeder _roleSeeder;
    private readonly AdminBootstrapOptions _options;
    private readonly ILogger<AdminBootstrapService> _logger;

    public AdminBootstrapService(
        UserManager<ApplicationUser> userManager,
        IRoleSeeder roleSeeder,
        IOptions<AdminBootstrapOptions> options,
        ILogger<AdminBootstrapService> logger)
    {
        _userManager = userManager;
        _roleSeeder = roleSeeder;
        _options = options.Value;
        _logger = logger;
    }

    public async Task<AdminBootstrapResult> BootstrapAsync(CancellationToken cancellationToken = default)
    {
        if (await _userManager.Users.AnyAsync(cancellationToken))
        {
            return AdminBootstrapResult.SkippedUsersExist;
        }

        if (!_options.IsConfigured)
        {
            _logger.LogWarning(
                "No users exist and {Section}:AdminUserName/AdminPassword are not configured. No administrator was created.",
                AdminBootstrapOptions.SectionName);
            return AdminBootstrapResult.SkippedNotConfigured;
        }

        await _roleSeeder.SeedAsync(cancellationToken);

        var userName = _options.AdminUserName!.Trim();
        var admin = new ApplicationUser
        {
            UserName = userName,
            DisplayName = string.IsNullOrWhiteSpace(_options.AdminDisplayName) ? userName : _options.AdminDisplayName.Trim(),
            MustChangePassword = true,
            IsActive = true,
            CreatedAtUtc = DateTime.UtcNow
        };

        var created = await _userManager.CreateAsync(admin, _options.AdminPassword!);
        if (!created.Succeeded)
        {
            throw new InvalidOperationException(
                $"Could not create bootstrap administrator '{userName}': {RoleSeeder.DescribeErrors(created)}");
        }

        var addedToRole = await _userManager.AddToRoleAsync(admin, Roles.Admin);
        if (!addedToRole.Succeeded)
        {
            throw new InvalidOperationException(
                $"Could not assign role '{Roles.Admin}' to '{userName}': {RoleSeeder.DescribeErrors(addedToRole)}");
        }

        _logger.LogWarning(
            "Bootstrap administrator '{UserName}' created. Remove the {Section} settings now.",
            userName, AdminBootstrapOptions.SectionName);
        return AdminBootstrapResult.Created;
    }
}
