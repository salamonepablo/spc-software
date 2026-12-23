using System.Security.Claims;
using SPC.API.Contracts.Auth;
using SPC.API.Services.Security;
using SPC.Shared.Security;

namespace SPC.API.Endpoints;

/// <summary>
/// Authentication endpoints (S2, S3, S5, S7). Login steps are anonymous and rate limited; the rest needs a bearer token.
/// While the token carries must_change_password only /me, /change-password and /logout are usable here.
/// </summary>
public static class AuthEndpoints
{
    public static IEndpointRouteBuilder MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/auth").WithTags("Auth");

        group.MapPost("/login", async (LoginRequest request, HttpContext http, IAuthService auth, CancellationToken ct) =>
                ToResult(await auth.LoginAsync(request, ClientIp(http), ct)))
            .AllowAnonymous()
            .RequireRateLimiting(LoginRateLimitOptions.PolicyName)
            .WithName("Login");

        group.MapPost("/login/2fa", async (TwoFactorLoginRequest request, HttpContext http, IAuthService auth, CancellationToken ct) =>
                ToResult(await auth.LoginWithTwoFactorAsync(request, ClientIp(http), ct)))
            .AllowAnonymous()
            .RequireRateLimiting(LoginRateLimitOptions.PolicyName)
            .WithName("LoginWithTwoFactor");

        group.MapPost("/login/recovery", async (RecoveryCodeLoginRequest request, HttpContext http, IAuthService auth, CancellationToken ct) =>
                ToResult(await auth.LoginWithRecoveryCodeAsync(request, ClientIp(http), ct)))
            .AllowAnonymous()
            .RequireRateLimiting(LoginRateLimitOptions.PolicyName)
            .WithName("LoginWithRecoveryCode");

        group.MapPost("/refresh", async (RefreshTokenRequest request, HttpContext http, IAuthService auth, CancellationToken ct) =>
                ToResult(await auth.RefreshAsync(request.RefreshToken, ClientIp(http), ct)))
            .AllowAnonymous()
            .WithName("RefreshToken");

        var authenticated = group.MapGroup(string.Empty).RequireAuthorization();

        authenticated.MapPost("/logout", async (LogoutRequest request, ClaimsPrincipal user, IAuthService auth, CancellationToken ct) =>
            {
                await auth.LogoutAsync(UserId(user), request.RefreshToken, ct);
                return Results.NoContent();
            })
            .WithName("Logout");

        authenticated.MapGet("/me", async (ClaimsPrincipal user, IAuthService auth, CancellationToken ct) =>
            {
                var current = await auth.GetCurrentUserAsync(UserId(user), ct);
                return current is null ? Results.Unauthorized() : Results.Ok(current);
            })
            .WithName("GetCurrentUser");

        authenticated.MapPut("/me/language", async (SetLanguageRequest request, ClaimsPrincipal user, IAuthService auth, CancellationToken ct) =>
                await auth.SetPreferredLanguageAsync(UserId(user), request.Language, ct) switch
                {
                    LanguageChangeResult.Changed => Results.NoContent(),
                    LanguageChangeResult.Unsupported => Results.BadRequest(new AuthErrorResponse(AuthMessages.UnsupportedLanguage)),
                    _ => Results.Unauthorized()
                })
            .WithName("SetPreferredLanguage");

        authenticated.MapPost("/change-password", async (
                ChangePasswordRequest request, ClaimsPrincipal user, HttpContext http, IAuthService auth, CancellationToken ct) =>
            {
                var result = await auth.ChangePasswordAsync(UserId(user), request, ClientIp(http), ct);
                if (result.UserNotFound)
                {
                    return Results.Unauthorized();
                }

                return result.Succeeded
                    ? Results.Ok(result.Tokens)
                    : Results.BadRequest(new AuthErrorResponse(AuthMessages.PasswordChangeFailed, result.Errors));
            })
            .WithName("ChangePassword");

        var twoFactor = authenticated.MapGroup("/2fa").AddEndpointFilter(RejectWhenPasswordChangeRequired);

        twoFactor.MapPost("/setup", async (ClaimsPrincipal user, ITwoFactorManagementService service, CancellationToken ct) =>
                ToResult(await service.BeginSetupAsync(UserId(user), ct)))
            .WithName("SetupTwoFactor");

        twoFactor.MapPost("/enable", async (TwoFactorCodeRequest request, ClaimsPrincipal user, ITwoFactorManagementService service, CancellationToken ct) =>
                ToResult(await service.EnableAsync(UserId(user), request.Code, ct)))
            .WithName("EnableTwoFactor");

        twoFactor.MapPost("/disable", async (DisableTwoFactorRequest request, ClaimsPrincipal user, ITwoFactorManagementService service, CancellationToken ct) =>
            {
                var result = await service.DisableAsync(UserId(user), request, ct);
                return result.Succeeded ? Results.NoContent() : ToResult(result);
            })
            .WithName("DisableTwoFactor");

        twoFactor.MapPost("/recovery-codes", async (TwoFactorCodeRequest request, ClaimsPrincipal user, ITwoFactorManagementService service, CancellationToken ct) =>
                ToResult(await service.RegenerateRecoveryCodesAsync(UserId(user), request.Code, ct)))
            .WithName("RegenerateRecoveryCodes");

        return app;
    }

    private static IResult ToResult(AuthResult result)
    {
        if (result.Tokens is not null)
        {
            return Results.Ok(result.Tokens);
        }

        if (result.TwoFactor is not null)
        {
            return Results.Ok(result.TwoFactor);
        }

        var message = result.Failure switch
        {
            AuthFailure.LockedOut => AuthMessages.LockedOut,
            AuthFailure.InvalidTwoFactorChallenge => AuthMessages.InvalidTwoFactorChallenge,
            AuthFailure.InvalidTwoFactorCode => AuthMessages.InvalidTwoFactorCode,
            AuthFailure.InvalidRecoveryCode => AuthMessages.InvalidRecoveryCode,
            AuthFailure.InvalidRefreshToken => AuthMessages.InvalidRefreshToken,
            _ => AuthMessages.InvalidCredentials
        };
        return Results.Json(new AuthErrorResponse(message), statusCode: StatusCodes.Status401Unauthorized);
    }

    private static IResult ToResult<T>(TwoFactorResult<T> result)
    {
        if (result.UserNotFound)
        {
            return Results.Unauthorized();
        }

        return result.Succeeded
            ? Results.Ok(result.Value)
            : Results.BadRequest(new AuthErrorResponse(result.Error!));
    }

    private static async ValueTask<object?> RejectWhenPasswordChangeRequired(
        EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        if (context.HttpContext.User.HasClaim(SpcClaimTypes.MustChangePassword, "true"))
        {
            return Results.Json(new AuthErrorResponse(AuthMessages.MustChangePassword), statusCode: StatusCodes.Status403Forbidden);
        }

        return await next(context);
    }

    private static string UserId(ClaimsPrincipal user) => user.FindFirstValue(SpcClaimTypes.UserId) ?? string.Empty;

    private static string? ClientIp(HttpContext http) => http.Connection.RemoteIpAddress?.ToString();
}
