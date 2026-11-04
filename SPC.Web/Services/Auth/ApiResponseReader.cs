using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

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

    public static async Task<ApiResult<T>> ReadAsync<T>(HttpResponseMessage response, CancellationToken cancellationToken = default)
    {
        if (response.IsSuccessStatusCode)
        {
            var value = await response.Content.ReadFromJsonAsync<T>(cancellationToken);
            return value is not null ? ApiResult<T>.Success(value) : ApiResult<T>.Failure(UnexpectedError);
        }

        return ApiResult<T>.Failure(await ReadErrorAsync(response, cancellationToken));
    }

    public static async Task<ApiResult<bool>> ReadNoContentAsync(HttpResponseMessage response, CancellationToken cancellationToken = default) =>
        response.IsSuccessStatusCode ? ApiResult<bool>.Success(true) : ApiResult<bool>.Failure(await ReadErrorAsync(response, cancellationToken));

    public static async Task<string> ReadErrorAsync(HttpResponseMessage response, CancellationToken cancellationToken = default)
    {
        try
        {
            var body = await response.Content.ReadFromJsonAsync<ApiErrorBodyDto>(cancellationToken);
            if (!string.IsNullOrWhiteSpace(body?.Error))
            {
                return body.Errors is { Count: > 0 } errors ? $"{body.Error}: {string.Join(" ", errors)}" : body.Error;
            }
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException or InvalidOperationException)
        {
            // No JSON body; fall through to the status-based message.
        }

        return response.StatusCode switch
        {
            HttpStatusCode.Unauthorized => SessionExpired,
            HttpStatusCode.Forbidden => Forbidden,
            _ => UnexpectedError
        };
    }
}
