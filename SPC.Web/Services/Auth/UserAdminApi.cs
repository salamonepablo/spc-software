using System.Net.Http.Json;

namespace SPC.Web.Services.Auth;

public sealed class UserDto
{
    public string Id { get; set; } = string.Empty;
    public string UserName { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public List<string> Roles { get; set; } = [];
    public bool IsActive { get; set; }
    public bool TwoFactorEnabled { get; set; }
    public bool MustChangePassword { get; set; }
    public DateTime? LockedOutUntilUtc { get; set; }
    public int? SalesRepId { get; set; }
    public DateTime CreatedAtUtc { get; set; }

    public string Role => Roles.FirstOrDefault() ?? string.Empty;
    public bool IsLockedOut => LockedOutUntilUtc.HasValue;
}

public sealed class CreateUserDto
{
    public string UserName { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string Role { get; set; } = SPC.Shared.Security.Roles.Consulta;
    public string InitialPassword { get; set; } = string.Empty;
    public int? SalesRepId { get; set; }
}

public sealed class UpdateUserDto
{
    public string DisplayName { get; set; } = string.Empty;
    public string Role { get; set; } = SPC.Shared.Security.Roles.Consulta;
    public int? SalesRepId { get; set; }
}

/// <summary>
/// Admin user management (<c>/api/users</c>, AdminOnly in the API).
/// </summary>
public interface IUserAdminApi
{
    Task<ApiResult<List<UserDto>>> GetUsersAsync(CancellationToken cancellationToken = default);
    Task<ApiResult<UserDto>> CreateUserAsync(CreateUserDto user, CancellationToken cancellationToken = default);
    Task<ApiResult<UserDto>> UpdateUserAsync(string id, UpdateUserDto user, CancellationToken cancellationToken = default);
    Task<ApiResult<UserDto>> DisableUserAsync(string id, CancellationToken cancellationToken = default);
    Task<ApiResult<UserDto>> EnableUserAsync(string id, CancellationToken cancellationToken = default);
    Task<ApiResult<UserDto>> ResetPasswordAsync(string id, string newPassword, CancellationToken cancellationToken = default);
    Task<ApiResult<UserDto>> ResetTwoFactorAsync(string id, CancellationToken cancellationToken = default);
    Task<ApiResult<UserDto>> UnlockUserAsync(string id, CancellationToken cancellationToken = default);
}

public sealed class UserAdminApi(HttpClient http, ILogger<UserAdminApi> logger) : IUserAdminApi
{
    public Task<ApiResult<List<UserDto>>> GetUsersAsync(CancellationToken cancellationToken = default) =>
        SendAsync<List<UserDto>>(() => http.GetAsync("/api/users", cancellationToken), cancellationToken);

    public Task<ApiResult<UserDto>> CreateUserAsync(CreateUserDto user, CancellationToken cancellationToken = default) =>
        SendAsync<UserDto>(() => http.PostAsJsonAsync("/api/users", user, cancellationToken), cancellationToken);

    public Task<ApiResult<UserDto>> UpdateUserAsync(string id, UpdateUserDto user, CancellationToken cancellationToken = default) =>
        SendAsync<UserDto>(() => http.PutAsJsonAsync(UserPath(id), user, cancellationToken), cancellationToken);

    public Task<ApiResult<UserDto>> DisableUserAsync(string id, CancellationToken cancellationToken = default) =>
        PostActionAsync(id, "disable", cancellationToken);

    public Task<ApiResult<UserDto>> EnableUserAsync(string id, CancellationToken cancellationToken = default) =>
        PostActionAsync(id, "enable", cancellationToken);

    public Task<ApiResult<UserDto>> ResetPasswordAsync(string id, string newPassword, CancellationToken cancellationToken = default) =>
        SendAsync<UserDto>(() => http.PostAsJsonAsync($"{UserPath(id)}/reset-password", new { newPassword }, cancellationToken), cancellationToken);

    public Task<ApiResult<UserDto>> ResetTwoFactorAsync(string id, CancellationToken cancellationToken = default) =>
        PostActionAsync(id, "reset-2fa", cancellationToken);

    public Task<ApiResult<UserDto>> UnlockUserAsync(string id, CancellationToken cancellationToken = default) =>
        PostActionAsync(id, "unlock", cancellationToken);

    private Task<ApiResult<UserDto>> PostActionAsync(string id, string action, CancellationToken cancellationToken) =>
        SendAsync<UserDto>(() => http.PostAsync($"{UserPath(id)}/{action}", content: null, cancellationToken), cancellationToken);

    private static string UserPath(string id) => $"/api/users/{Uri.EscapeDataString(id)}";

    private async Task<ApiResult<T>> SendAsync<T>(Func<Task<HttpResponseMessage>> send, CancellationToken cancellationToken)
    {
        try
        {
            using var response = await send();
            return await ApiResponseReader.ReadAsync<T>(response, cancellationToken);
        }
        catch (HttpRequestException ex)
        {
            logger.LogError(ex, "Error calling the user management API");
            return ApiResult<T>.Failure(ApiResponseReader.UnexpectedError);
        }
    }
}
