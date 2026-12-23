using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using SPC.Shared.Security;

namespace SPC.Web.Services.Auth;

/// <summary>
/// Maps API responses to <see cref="ApiResult{T}"/>, keeping the API's <c>error</c> text (plus <c>errors</c>, joined)
/// so pages can show it as-is.
/// </summary>
public static class ApiResponseReader
{
    public const string UnexpectedError = "No se pudo completar la operación. Intente nuevamente.";
    public const string SessionExpired = "La sesión expiró. Ingrese nuevamente.";
    public const string Forbidden = "No tiene permisos para esta operación.";

    public static ApiError Unexpected { get; } = ApiError.Of(AuthErrorCodes.Unexpected, UnexpectedError);

    public static async Task<ApiResult<T>> ReadAsync<T>(HttpResponseMessage response, CancellationToken cancellationToken = default)
    {
        if (response.IsSuccessStatusCode)
        {
            var value = await response.Content.ReadFromJsonAsync<T>(cancellationToken);
            return value is not null ? ApiResult<T>.Success(value) : ApiResult<T>.FromError(Unexpected);
        }

        return ApiResult<T>.FromError(await ReadApiErrorAsync(response, cancellationToken));
    }

    public static async Task<ApiResult<bool>> ReadNoContentAsync(HttpResponseMessage response, CancellationToken cancellationToken = default) =>
        response.IsSuccessStatusCode ? ApiResult<bool>.Success(true) : ApiResult<bool>.FromError(await ReadApiErrorAsync(response, cancellationToken));

    public static async Task<string> ReadErrorAsync(HttpResponseMessage response, CancellationToken cancellationToken = default) =>
        (await ReadApiErrorAsync(response, cancellationToken)).PlainText;

    /// <summary>
    /// The API error body with its codes; without a usable body, the Web-origin error of the status code.
    /// </summary>
    public static async Task<ApiError> ReadApiErrorAsync(HttpResponseMessage response, CancellationToken cancellationToken = default)
    {
        try
        {
            var body = await response.Content.ReadFromJsonAsync<ApiErrorBodyDto>(cancellationToken);
            if (ApiError.From(body) is { } error)
            {
                return error;
            }
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException or InvalidOperationException)
        {
            // No JSON body; fall through to the status-based message.
        }

        return response.StatusCode switch
        {
            HttpStatusCode.Unauthorized => ApiError.Of(AuthErrorCodes.SessionExpired, SessionExpired),
            HttpStatusCode.Forbidden => ApiError.Of(AuthErrorCodes.Forbidden, Forbidden),
            _ => Unexpected
        };
    }
}
