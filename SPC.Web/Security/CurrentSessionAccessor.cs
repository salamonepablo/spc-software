using System.Security.Claims;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;

namespace SPC.Web.Security;

/// <summary>
/// Session id of the current user: from the circuit's <see cref="AuthenticationStateProvider"/> inside an
/// interactive circuit (where <see cref="IHttpContextAccessor"/> is not reliable), otherwise from the HTTP request.
/// </summary>
public sealed class CurrentSessionAccessor(CircuitServicesAccessor circuitServices, IHttpContextAccessor httpContextAccessor)
    : ICurrentSessionAccessor
{
    public async ValueTask<string?> GetSessionIdAsync()
    {
        if (circuitServices.Services?.GetService<AuthenticationStateProvider>() is { } provider)
        {
            try
            {
                var state = await provider.GetAuthenticationStateAsync();
                if (SessionId(state.User) is { } circuitSession)
                {
                    return circuitSession;
                }
            }
            catch (InvalidOperationException)
            {
                // Authentication state not initialized for this scope; fall back to the HTTP request.
            }
        }

        return SessionId(httpContextAccessor.HttpContext?.User);
    }

    public static string? SessionId(ClaimsPrincipal? user) =>
        user?.Identity?.IsAuthenticated == true ? user.FindFirstValue(WebClaimTypes.SessionId) : null;
}

/// <summary>
/// Inside a circuit, sends the user to the login page with a full page load (the cookie is then rejected because
/// its server-side tokens are gone). Outside a circuit the next request is redirected by cookie validation.
/// </summary>
public sealed class CircuitSessionExpiredNotifier(CircuitServicesAccessor circuitServices, ILogger<CircuitSessionExpiredNotifier> logger)
    : ISessionExpiredNotifier
{
    public void NotifySessionExpired()
    {
        if (circuitServices.Services?.GetService<NavigationManager>() is not { } navigation)
        {
            return;
        }

        try
        {
            var returnUrl = "/" + navigation.ToBaseRelativePath(navigation.Uri);
            navigation.NavigateTo($"/login?returnUrl={Uri.EscapeDataString(returnUrl)}", forceLoad: true);
        }
        catch (Exception ex) when (ex is InvalidOperationException or NavigationException)
        {
            logger.LogWarning(ex, "Could not redirect the expired session to the login page");
        }
    }
}
