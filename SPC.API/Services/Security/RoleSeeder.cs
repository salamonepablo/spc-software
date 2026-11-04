using Microsoft.AspNetCore.Identity;
using SPC.Shared.Security;

namespace SPC.API.Services.Security;

public interface IRoleSeeder
{
    /// <summary>
    /// Creates the missing application roles. Safe to call on every start.
    /// </summary>
    Task SeedAsync(CancellationToken cancellationToken = default);
}

public class RoleSeeder : IRoleSeeder
{
    private readonly RoleManager<IdentityRole> _roleManager;

    public RoleSeeder(RoleManager<IdentityRole> roleManager)
    {
        _roleManager = roleManager;
    }

    public async Task SeedAsync(CancellationToken cancellationToken = default)
    {
        foreach (var roleName in Roles.All)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (await _roleManager.RoleExistsAsync(roleName))
            {
                continue;
            }

            var result = await _roleManager.CreateAsync(new IdentityRole(roleName));
            if (!result.Succeeded)
            {
                throw new InvalidOperationException(
                    $"Could not create role '{roleName}': {DescribeErrors(result)}");
            }
        }
    }

    internal static string DescribeErrors(IdentityResult result) =>
        string.Join("; ", result.Errors.Select(e => $"{e.Code}: {e.Description}"));
}
