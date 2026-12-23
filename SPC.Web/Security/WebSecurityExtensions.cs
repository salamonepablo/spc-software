using System.Net;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components.Server.Circuits;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using SPC.Shared.Security;
using SPC.Web.Services;
using SPC.Web.Services.Auth;

namespace SPC.Web.Security;

/// <summary>
/// Registration of the Web session (S4, S5): cookie authentication, server-side token store, bearer forwarding
/// to the API, authorization policies and the login rate limit.
/// </summary>
public static class WebSecurityExtensions
{
    public const string LoginRateLimitSection = "Security:RateLimit";

    public static IServiceCollection AddSpcWebSecurity(
        this IServiceCollection services, IWebHostEnvironment environment, Uri apiBaseAddress)
    {
        services.AddOptions<WebSessionOptions>().BindConfiguration(WebSessionOptions.SectionName);

        services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
            .AddCookie(CookieAuthenticationDefaults.AuthenticationScheme, options =>
            {
                options.Cookie.HttpOnly = true;
                options.Cookie.SameSite = SameSiteMode.Lax;
                options.Cookie.SecurePolicy = environment.IsDevelopment() ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
                options.Cookie.IsEssential = true;
                options.SlidingExpiration = true;
                options.LoginPath = WebLoginService.LoginPath;
                options.LogoutPath = "/logout";
                options.AccessDeniedPath = "/access-denied";
                options.ReturnUrlParameter = "returnUrl";
                options.Events.OnValidatePrincipal = ValidateServerSessionAsync;
            });
        services.AddOptions<CookieAuthenticationOptions>(CookieAuthenticationDefaults.AuthenticationScheme)
            .Configure<IOptions<WebSessionOptions>>((options, session) =>
                options.ExpireTimeSpan = TimeSpan.FromHours(session.Value.IdleHours));

        services.AddAuthorization(options =>
        {
            options.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build();
            options.AddPolicy(Policies.ReadAccess, policy => policy.RequireRole(Roles.All));
            options.AddPolicy(Policies.WriteAccess, policy => policy.RequireRole(UserCapabilities.WriteRoles));
            options.AddPolicy(Policies.AdminOnly, policy => policy.RequireRole(UserCapabilities.AdminRoles));
        });
        services.AddCascadingAuthenticationState();
        services.AddHttpContextAccessor();
        services.AddMemoryCache();

        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<IUserTokenStore, MemoryUserTokenStore>();
        services.AddSingleton<AuthApiClient>();
        services.AddSingleton<IAuthApiClient>(sp => sp.GetRequiredService<AuthApiClient>());
        services.AddSingleton<ITokenRefreshClient>(sp => sp.GetRequiredService<AuthApiClient>());
        services.AddSingleton<ISessionTokenService, SessionTokenService>();
        services.AddSingleton<CircuitServicesAccessor>();
        services.AddScoped<CircuitHandler, ServicesAccessorCircuitHandler>();
        services.AddSingleton<ICurrentSessionAccessor, CurrentSessionAccessor>();
        services.AddSingleton<ISessionExpiredNotifier, CircuitSessionExpiredNotifier>();
        services.AddScoped<WebLoginService>();
        services.AddHttpContextAccessor();
        services.AddScoped<CspNonce>();
        services.AddTransient<BearerTokenHandler>();

        services.AddHttpClient(AuthApiClient.ClientName, client => ConfigureApiClient(client, apiBaseAddress));
        services.AddHttpClient<IDocumentPdfClient, DocumentPdfClient>(client => client.BaseAddress = apiBaseAddress)
            .AddHttpMessageHandler<BearerTokenHandler>();
        services.AddHttpClient<IAccountApi, AccountApi>(client => ConfigureApiClient(client, apiBaseAddress))
            .AddHttpMessageHandler<BearerTokenHandler>();
        services.AddHttpClient<IUserAdminApi, UserAdminApi>(client => ConfigureApiClient(client, apiBaseAddress))
            .AddHttpMessageHandler<BearerTokenHandler>();

        services.AddLoginRateLimit();
        return services;
    }

    /// <summary>
    /// Typed clients that call business endpoints add the bearer handler with this.
    /// </summary>
    public static IHttpClientBuilder AddBearerToken(this IHttpClientBuilder builder) =>
        builder.AddHttpMessageHandler<BearerTokenHandler>();

    public static void ConfigureApiClient(HttpClient client, Uri apiBaseAddress)
    {
        client.BaseAddress = apiBaseAddress;
        client.DefaultRequestHeaders.Add("Accept", "application/json");
    }

    public static WebApplication UseSpcWebSecurity(this WebApplication app)
    {
        app.UseRateLimiter();
        app.UseAuthentication();
        app.UseMiddleware<MustChangePasswordMiddleware>();
        app.UseAuthorization();
        return app;
    }

    private static async Task ValidateServerSessionAsync(CookieValidatePrincipalContext context)
    {
        var sessionId = CurrentSessionAccessor.SessionId(context.Principal);
        var store = context.HttpContext.RequestServices.GetRequiredService<IUserTokenStore>();
        if (sessionId is not null && await store.GetAsync(sessionId, context.HttpContext.RequestAborted) is not null)
        {
            return;
        }

        // Cookie still valid but its tokens are gone (logout elsewhere, revoked session, Web restart).
        context.RejectPrincipal();
        await context.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
    }

    private static void AddLoginRateLimit(this IServiceCollection services)
    {
        services.AddRateLimiter(_ => { });
        // Read at first use so configuration added after registration (tests, environment) applies.
        services.AddOptions<RateLimiterOptions>().Configure<IConfiguration>((options, configuration) =>
        {
            var section = configuration.GetSection(LoginRateLimitSection);
            var permitLimit = section.GetValue("LoginPermitLimit", 10);
            var window = TimeSpan.FromSeconds(section.GetValue("LoginWindowSeconds", 60));

            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(http =>
                IsLoginPost(http.Request)
                    ? RateLimitPartition.GetFixedWindowLimiter(
                        http.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                        _ => new FixedWindowRateLimiterOptions { PermitLimit = permitLimit, Window = window, QueueLimit = 0 })
                    : RateLimitPartition.GetNoLimiter(string.Empty));
            options.OnRejected = async (context, cancellationToken) =>
            {
                context.HttpContext.Response.ContentType = "text/html; charset=utf-8";
                await context.HttpContext.Response.WriteAsync(TooManyAttemptsPage, cancellationToken);
            };
        });
    }

    private static bool IsLoginPost(HttpRequest request) =>
        HttpMethods.IsPost(request.Method)
        && (request.Path.Equals(WebLoginService.LoginPath, StringComparison.OrdinalIgnoreCase)
            || request.Path.Equals(WebLoginService.TwoFactorPath, StringComparison.OrdinalIgnoreCase)
            || request.Path.Equals("/login/recovery", StringComparison.OrdinalIgnoreCase));

    private static readonly string TooManyAttemptsPage =
        "<!DOCTYPE html><html lang=\"es\"><head><meta charset=\"utf-8\" /><title>SPC - Demasiados intentos</title></head>" +
        "<body style=\"font-family:sans-serif;max-width:32rem;margin:4rem auto\">" +
        $"<h1>Demasiados intentos</h1><p>{WebUtility.HtmlEncode(WebLoginService.TooManyAttemptsMessage)}</p>" +
        "<p><a href=\"/login\">Volver al inicio de sesión</a></p></body></html>";
}
