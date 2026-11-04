using Microsoft.AspNetCore.Authorization;
using SPC.Shared.Security;

namespace SPC.Web.Security;

/// <summary>
/// While the cookie carries <c>must_change_password</c>, every protected route redirects to the change-password page
/// (S8). Anonymous endpoints (login, static assets), the change-password page itself and logout stay reachable.
/// </summary>
public sealed class MustChangePasswordMiddleware(RequestDelegate next)
{
    private static readonly string[] AllowedPaths = [WebLoginService.ChangePasswordPath, "/logout"];

    public Task InvokeAsync(HttpContext context)
    {
        if (!context.User.HasClaim(SpcClaimTypes.MustChangePassword, "true")
            || IsAllowed(context))
        {
            return next(context);
        }

        context.Response.Redirect(WebLoginService.ChangePasswordPath);
        return Task.CompletedTask;
    }

    private static bool IsAllowed(HttpContext context)
    {
        if (context.GetEndpoint()?.Metadata.GetMetadata<IAllowAnonymous>() is not null)
        {
            return true;
        }

        var path = context.Request.Path;
        return AllowedPaths.Any(allowed => path.Equals(allowed, StringComparison.OrdinalIgnoreCase));
    }
}
