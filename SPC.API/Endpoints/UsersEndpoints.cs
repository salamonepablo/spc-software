using System.Security.Claims;
using SPC.API.Contracts.Auth;
using SPC.API.Contracts.Users;
using SPC.API.Services.Security;
using SPC.Shared.Security;

namespace SPC.API.Endpoints;

/// <summary>
/// Admin user management (S3, S4). Every route, including GET, requires AdminOnly. There is no delete: users are
/// disabled so the audit trail keeps pointing at them.
/// </summary>
public static class UsersEndpoints
{
    public static IEndpointRouteBuilder MapUsersEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/users").WithTags("Users").RequireAuthorization(Policies.AdminOnly);

        group.MapGet("/", async (IUserManagementService service, CancellationToken ct) =>
                Results.Ok(await service.ListAsync(ct)))
            .WithName("ListUsers");

        group.MapGet("/{id}", async (string id, IUserManagementService service, CancellationToken ct) =>
                await service.GetAsync(id, ct) is { } user
                    ? Results.Ok(user)
                    : Results.NotFound(AuthErrorResponses.Of(UserManagementMessages.UserNotFound, AuthErrorCodes.UserNotFound)))
            .WithName("GetUser");

        group.MapPost("/", async (CreateUserRequest request, IUserManagementService service, CancellationToken ct) =>
            {
                var result = await service.CreateAsync(request, ct);
                return result.Status == UserManagementStatus.Succeeded
                    ? Results.Created($"/api/users/{result.User!.Id}", result.User)
                    : ToResult(result);
            })
            .WithName("CreateUser");

        group.MapPut("/{id}", async (string id, UpdateUserRequest request, ClaimsPrincipal actor, IUserManagementService service, CancellationToken ct) =>
                ToResult(await service.UpdateAsync(ActorId(actor), id, request, ct)))
            .WithName("UpdateUser");

        group.MapPost("/{id}/disable", async (string id, ClaimsPrincipal actor, IUserManagementService service, CancellationToken ct) =>
                ToResult(await service.DisableAsync(ActorId(actor), id, ct)))
            .WithName("DisableUser");

        group.MapPost("/{id}/enable", async (string id, IUserManagementService service, CancellationToken ct) =>
                ToResult(await service.EnableAsync(id, ct)))
            .WithName("EnableUser");

        group.MapPost("/{id}/reset-password", async (string id, ResetPasswordRequest request, IUserManagementService service, CancellationToken ct) =>
                ToResult(await service.ResetPasswordAsync(id, request, ct)))
            .WithName("ResetUserPassword");

        group.MapPost("/{id}/reset-2fa", async (string id, IUserManagementService service, CancellationToken ct) =>
                ToResult(await service.ResetTwoFactorAsync(id, ct)))
            .WithName("ResetUserTwoFactor");

        group.MapPost("/{id}/unlock", async (string id, IUserManagementService service, CancellationToken ct) =>
                ToResult(await service.UnlockAsync(id, ct)))
            .WithName("UnlockUser");

        return app;
    }

    private static IResult ToResult(UserManagementResult result) => result.Status switch
    {
        UserManagementStatus.Succeeded => Results.Ok(result.User),
        UserManagementStatus.NotFound => Results.NotFound(AuthErrorResponses.Of(result.Error!, result.Code ?? AuthErrorCodes.UserNotFound)),
        _ => Results.BadRequest(AuthErrorResponses.Of(result.Error!, result.Code ?? AuthErrorCodes.Unknown, result.Details))
    };

    private static string ActorId(ClaimsPrincipal actor) => actor.FindFirstValue(SpcClaimTypes.UserId) ?? string.Empty;
}
