using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using SPC.Web.Security;

namespace SPC.Web.Services.Auth;

/// <summary>
/// Auth endpoints of the API through the named client <see cref="ClientName"/>, which has no bearer handler.
/// Singleton: also serves <see cref="ITokenRefreshClient"/> for <see cref="SessionTokenService"/>.
/// </summary>
public sealed class AuthApiClient(IHttpClientFactory httpClientFactory) : IAuthApiClient, ITokenRefreshClient
{
    public const string ClientName = "SpcAuthApi";

    public Task<AuthApiResult> LoginAsync(
        string userName, string password, string? deviceToken, string? clientIp, CancellationToken cancellationToken) =>
        PostAsync("/api/auth/login", new { userName, password, deviceToken }, clientIp, accessToken: null, cancellationToken);

    public Task<AuthApiResult> LoginWithTwoFactorAsync(
        string twoFactorToken, string code, bool rememberDevice, string? clientIp, CancellationToken cancellationToken) =>
        PostAsync("/api/auth/login/2fa", new { twoFactorToken, code, rememberDevice }, clientIp, accessToken: null, cancellationToken);

    public Task<AuthApiResult> LoginWithRecoveryCodeAsync(
        string twoFactorToken, string recoveryCode, string? clientIp, CancellationToken cancellationToken) =>
        PostAsync("/api/auth/login/recovery", new { twoFactorToken, recoveryCode }, clientIp, accessToken: null, cancellationToken);

    public Task<AuthApiResult> ChangePasswordAsync(
        string accessToken, string currentPassword, string newPassword, string? clientIp, CancellationToken cancellationToken) =>
        PostAsync("/api/auth/change-password", new { currentPassword, newPassword }, clientIp, accessToken, cancellationToken);

    public async Task<bool> SetPreferredLanguageAsync(
        string accessToken, string language, string? clientIp, CancellationToken cancellationToken) =>
        (await PostAsync("/api/auth/me/language", new { language }, clientIp, accessToken, cancellationToken, HttpMethod.Put)).StatusCode is >= 200 and < 300;

    public async Task LogoutAsync(string accessToken, string refreshToken, CancellationToken cancellationToken)
    {
        await PostAsync("/api/auth/logout", new { refreshToken }, clientIp: null, accessToken, cancellationToken);
    }

    public async Task<TokenRefreshResult> RefreshAsync(string refreshToken, string? clientIp, CancellationToken cancellationToken)
    {
        var result = await PostAsync("/api/auth/refresh", new { refreshToken }, clientIp, accessToken: null, cancellationToken);
        if (result.Tokens is { } tokens)
        {
            return TokenRefreshResult.Success(new UserSessionTokens(tokens.AccessToken, tokens.AccessTokenExpiresAtUtc, tokens.RefreshToken));
        }

        return result.Unavailable ? TokenRefreshResult.Unavailable() : TokenRefreshResult.Rejected();
    }

    private async Task<AuthApiResult> PostAsync(
        string path, object body, string? clientIp, string? accessToken, CancellationToken cancellationToken,
        HttpMethod? method = null)
    {
        try
        {
            using var request = new HttpRequestMessage(method ?? HttpMethod.Post, path) { Content = JsonContent.Create(body) };
            if (!string.IsNullOrWhiteSpace(clientIp))
            {
                request.Headers.TryAddWithoutValidation("X-Forwarded-For", clientIp);
            }

            if (accessToken is not null)
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
            }

            using var response = await httpClientFactory.CreateClient(ClientName).SendAsync(request, cancellationToken);
            return await ReadAsync(response, cancellationToken);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            return new AuthApiResult { Unavailable = true, StatusCode = 0 };
        }
    }

    private static async Task<AuthApiResult> ReadAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        var status = (int)response.StatusCode;
        if (response.StatusCode == HttpStatusCode.NoContent)
        {
            return new AuthApiResult { StatusCode = status };
        }

        var json = await response.Content.ReadAsStringAsync(cancellationToken);
        if (response.IsSuccessStatusCode)
        {
            using var document = Parse(json);
            if (TryReadTwoFactorChallenge(document?.RootElement, out var challengeToken))
            {
                return new AuthApiResult { StatusCode = status, TwoFactorToken = challengeToken };
            }

            var tokens = Deserialize<AuthTokensDto>(json);
            return tokens is { AccessToken.Length: > 0 }
                ? new AuthApiResult { StatusCode = status, Tokens = tokens }
                : new AuthApiResult { StatusCode = status };
        }

        var error = Deserialize<ApiErrorBodyDto>(json);
        return new AuthApiResult
        {
            StatusCode = status,
            Error = string.IsNullOrWhiteSpace(error?.Error) ? null : error.Error,
            Errors = error?.Errors ?? [],
            Detail = ApiError.From(error),
            Unavailable = status >= 500
        };
    }

    /// <summary>A 200 body that asks for the second step: <c>requiresTwoFactor: true</c> with a <c>twoFactorToken</c>.</summary>
    private static bool TryReadTwoFactorChallenge(JsonElement? root, out string? token)
    {
        token = null;
        if (root is not { ValueKind: JsonValueKind.Object } body)
        {
            return false;
        }

        var requiresTwoFactor = body.TryGetProperty("requiresTwoFactor", out var requires) && requires.ValueKind == JsonValueKind.True;
        if (!requiresTwoFactor || !body.TryGetProperty("twoFactorToken", out var challenge))
        {
            return false;
        }

        token = challenge.GetString();
        return true;
    }

    private static JsonDocument? Parse(string json)
    {
        try
        {
            return string.IsNullOrWhiteSpace(json) ? null : JsonDocument.Parse(json);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static T? Deserialize<T>(string json)
    {
        try
        {
            return string.IsNullOrWhiteSpace(json) ? default : JsonSerializer.Deserialize<T>(json, JsonSerializerOptions.Web);
        }
        catch (JsonException)
        {
            return default;
        }
    }
}
