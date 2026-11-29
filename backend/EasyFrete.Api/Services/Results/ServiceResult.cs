namespace EasyFrete.Api.Services.Results;

public sealed record ServiceResult<T>(
    bool Success,
    int StatusCode,
    string? Error,
    T? Data)
{
    public static ServiceResult<T> Ok(T data) =>
        new(true, StatusCodes.Status200OK, null, data);

    public static ServiceResult<T> Fail(int statusCode, string error) =>
        new(false, statusCode, error, default);
}
