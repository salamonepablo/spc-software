using System.Net.Http.Json;

namespace SPC.Web.Services.Auth;

/// <summary>
/// Self-service account endpoints of the current user ("Mi cuenta"): profile and 2FA management.
/// </summary>
public interface IAccountApi
{
    Task<ApiResult<CurrentUserDto>> GetCurrentUserAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Stores the preferred UI language of the user; null clears it.
    /// </summary>
    Task<ApiResult<bool>> SetPreferredLanguageAsync(string? language, CancellationToken cancellationToken = default);

    Task<ApiResult<TwoFactorSetupDto>> BeginTwoFactorSetupAsync(CancellationToken cancellationToken = default);

    Task<ApiResult<RecoveryCodesDto>> EnableTwoFactorAsync(string code, CancellationToken cancellationToken = default);

    Task<ApiResult<bool>> DisableTwoFactorAsync(string? code, string? password, CancellationToken cancellationToken = default);

    Task<ApiResult<RecoveryCodesDto>> RegenerateRecoveryCodesAsync(string code, CancellationToken cancellationToken = default);
}

/// <summary>
/// Typed client with the session bearer token (<see cref="SPC.Web.Security.BearerTokenHandler"/>).
/// </summary>
public sealed class AccountApi(HttpClient http, ILogger<AccountApi> logger) : IAccountApi
{
    public Task<ApiResult<CurrentUserDto>> GetCurrentUserAsync(CancellationToken cancellationToken = default) =>
        SendAsync<CurrentUserDto>(() => http.GetAsync("/api/auth/me", cancellationToken), cancellationToken);

    public async Task<ApiResult<bool>> SetPreferredLanguageAsync(string? language, CancellationToken cancellationToken = default)
    {
        try
        {
            using var response = await http.PutAsJsonAsync("/api/auth/me/language", new { language }, cancellationToken);
            return await ApiResponseReader.ReadNoContentAsync(response, cancellationToken);
        }
        catch (HttpRequestException ex)
        {
            logger.LogError(ex, "Error saving the preferred language");
            return ApiResult<bool>.Failure(ApiResponseReader.UnexpectedError);
        }
    }

    public Task<ApiResult<TwoFactorSetupDto>> BeginTwoFactorSetupAsync(CancellationToken cancellationToken = default) =>
        SendAsync<TwoFactorSetupDto>(() => http.PostAsync("/api/auth/2fa/setup", content: null, cancellationToken), cancellationToken);

    public Task<ApiResult<RecoveryCodesDto>> EnableTwoFactorAsync(string code, CancellationToken cancellationToken = default) =>
        SendAsync<RecoveryCodesDto>(() => http.PostAsJsonAsync("/api/auth/2fa/enable", new { code = Normalize(code) }, cancellationToken), cancellationToken);

    public async Task<ApiResult<bool>> DisableTwoFactorAsync(string? code, string? password, CancellationToken cancellationToken = default)
    {
        try
        {
            var body = new
            {
                code = string.IsNullOrWhiteSpace(code) ? null : Normalize(code),
                password = string.IsNullOrEmpty(password) ? null : password
            };
            using var response = await http.PostAsJsonAsync("/api/auth/2fa/disable", body, cancellationToken);
            return await ApiResponseReader.ReadNoContentAsync(response, cancellationToken);
        }
        catch (HttpRequestException ex)
        {
            logger.LogError(ex, "Error disabling two-factor authentication");
            return ApiResult<bool>.Failure(ApiResponseReader.UnexpectedError);
        }
    }

    public Task<ApiResult<RecoveryCodesDto>> RegenerateRecoveryCodesAsync(string code, CancellationToken cancellationToken = default) =>
        SendAsync<RecoveryCodesDto>(() => http.PostAsJsonAsync("/api/auth/2fa/recovery-codes", new { code = Normalize(code) }, cancellationToken), cancellationToken);

    private async Task<ApiResult<T>> SendAsync<T>(Func<Task<HttpResponseMessage>> send, CancellationToken cancellationToken)
    {
        try
        {
            using var response = await send();
            return await ApiResponseReader.ReadAsync<T>(response, cancellationToken);
        }
        catch (HttpRequestException ex)
        {
            logger.LogError(ex, "Error calling the account API");
            return ApiResult<T>.Failure(ApiResponseReader.UnexpectedError);
        }
    }

    private static string Normalize(string code) => new(code.Where(c => !char.IsWhiteSpace(c) && c != '-').ToArray());
}
