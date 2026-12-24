using SPC.Web.Services.Auth;

namespace SPC.Web.Services;

/// <summary>
/// Outcome of an API call that carries the API <c>error</c> text (and its stable code in <see cref="ErrorInfo"/> for the auth and users API
/// or <see cref="BusinessError"/> for the business API) when the request is rejected.
/// </summary>
public sealed class ApiResult<T>
{
    private ApiResult(T? value, string? error, bool isSuccess, ApiError? errorInfo, BusinessApiError? businessError = null)
    {
        BusinessError = businessError;
        Value = value;
        Error = error;
        IsSuccess = isSuccess;
        ErrorInfo = errorInfo;
    }

    public T? Value { get; }
    public string? Error { get; }
    public bool IsSuccess { get; }

    /// <summary>
    /// The error with its code and translatable list items; null for errors without a code (business API).
    /// </summary>
    public ApiError? ErrorInfo { get; }

    /// <summary>
    /// The business API error with its code and parameters (see <c>BusinessErrorTexts</c>); null for errors without a
    /// usable body.
    /// </summary>
    public BusinessApiError? BusinessError { get; }

    public static ApiResult<T> Success(T value) => new(value, null, true, null);
    public static ApiResult<T> Failure(string? error) => new(default, error, false, null);
    public static ApiResult<T> FromBusinessError(BusinessApiError error) => new(default, error.Text, false, null, error);
    public static ApiResult<T> FromError(ApiError error) => new(default, error.PlainText, false, error);
}
