using Microsoft.AspNetCore.Authorization;
using SPC.Shared.Security;

namespace SPC.API.Services.Security;

/// <summary>
/// Authorization policies (S4). The fallback policy is ReadAccess, so an endpoint without explicit metadata is closed.
/// </summary>
public static class AuthorizationServiceCollectionExtensions
{
    public static IServiceCollection AddSpcAuthorization(this IServiceCollection services)
    {
        services.AddSingleton<IAuthorizationHandler, PasswordChangeNotRequiredHandler>();

        var readAccess = BuildPolicy(Roles.Consulta, Roles.Ventas, Roles.Admin);

        services.AddAuthorizationBuilder()
            .AddPolicy(Policies.ReadAccess, readAccess)
            .AddPolicy(Policies.WriteAccess, BuildPolicy(Roles.Ventas, Roles.Admin))
            .AddPolicy(Policies.AdminOnly, BuildPolicy(Roles.Admin))
            .SetFallbackPolicy(readAccess);

        return services;
    }

    private static AuthorizationPolicy BuildPolicy(params string[] roles) =>
        new AuthorizationPolicyBuilder()
            .RequireAuthenticatedUser()
            .RequireRole(roles)
            .AddRequirements(new PasswordChangeNotRequiredRequirement())
            .Build();
}

/// <summary>
/// Fails while the access token carries must_change_password (S8): the user can only reach the auth self-service
/// routes (/me, /change-password, /logout) until the password is changed.
/// </summary>
public sealed class PasswordChangeNotRequiredRequirement : IAuthorizationRequirement;

public sealed class PasswordChangeNotRequiredHandler : AuthorizationHandler<PasswordChangeNotRequiredRequirement>
{
    protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, PasswordChangeNotRequiredRequirement requirement)
    {
        if (!context.User.HasClaim(SpcClaimTypes.MustChangePassword, "true"))
        {
            context.Succeed(requirement);
        }

        return Task.CompletedTask;
    }
}
