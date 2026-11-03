namespace SPC.Web.Services;

/// <summary>
/// Outcome of an API call that carries the API <c>error</c> text when the request is rejected.
/// </summary>
public sealed class ApiResult<T>
{
    private ApiResult(T? value, string? error, bool isSuccess)
    {
        Value = value;
        Error = error;
        IsSuccess = isSuccess;
    }

    public T? Value { get; }
    public string? Error { get; }
    public bool IsSuccess { get; }

    public static ApiResult<T> Success(T value) => new(value, null, true);
    public static ApiResult<T> Failure(string? error) => new(default, error, false);
}
