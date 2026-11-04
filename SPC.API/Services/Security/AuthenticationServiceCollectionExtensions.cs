using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using SPC.Shared.Security;

namespace SPC.API.Services.Security;

public static class AuthenticationServiceCollectionExtensions
{
    /// <summary>
    /// JWT bearer authentication, auth services and the login rate limiter (S5, S7).
    /// Settings are read lazily so test hosts can override them.
    /// </summary>
    public static IServiceCollection AddSpcAuthentication(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<JwtOptions>()
            .Bind(configuration.GetSection(JwtOptions.SectionName))
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<JwtOptions>, JwtOptionsValidator>();
        services.Configure<LoginRateLimitOptions>(configuration.GetSection(LoginRateLimitOptions.SectionName));
        services.TryAddSingleton(TimeProvider.System);

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<IOptions<JwtOptions>>((bearer, jwt) =>
            {
                var options = jwt.Value;
                bearer.MapInboundClaims = false;
                bearer.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidIssuer = options.Issuer,
                    ValidateAudience = true,
                    ValidAudience = options.Audience,
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = TokenService.CreateSigningKey(options),
                    ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
                    ValidateLifetime = true,
                    RequireExpirationTime = true,
                    ClockSkew = TimeSpan.FromMinutes(1),
                    NameClaimType = SpcClaimTypes.UserName,
                    RoleClaimType = SpcClaimTypes.Role
                };
            });
        services.AddSpcAuthorization();

        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.AddPolicy(LoginRateLimitOptions.PolicyName, context =>
            {
                var settings = context.RequestServices.GetRequiredService<IOptions<LoginRateLimitOptions>>().Value;
                var clientIp = context.Connection.RemoteIpAddress?.ToString() ?? "unknown";
                return RateLimitPartition.GetFixedWindowLimiter(clientIp, _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = settings.LoginPermitLimit,
                    Window = TimeSpan.FromSeconds(settings.LoginWindowSeconds),
                    QueueLimit = 0,
                    AutoReplenishment = true
                });
            });
        });

        services.AddScoped<ITokenService, TokenService>();
        services.AddScoped<IRefreshTokenStore, RefreshTokenStore>();
        services.AddScoped<IRememberedDeviceStore, RememberedDeviceStore>();
        services.AddScoped<ITwoFactorChallengeStore, TwoFactorChallengeStore>();
        services.AddScoped<IAuthService, AuthService>();
        services.AddScoped<ITwoFactorManagementService, TwoFactorManagementService>();
        services.AddScoped<ISalesRepLookup, SalesRepLookup>();
        services.AddScoped<IUserManagementService, UserManagementService>();

        return services;
    }

    /// <summary>
    /// Resolves the JWT settings right after Build so a missing or short signing key stops startup before migrations.
    /// </summary>
    public static void ValidateSpcAuthenticationOptions(this IServiceProvider services) =>
        _ = services.GetRequiredService<IOptions<JwtOptions>>().Value;
}
