namespace Workshop.Api.Application.Common;

public sealed record CommandResult<T>(int StatusCode, T? Value, string? Code = null, string? Message = null)
{
    public static CommandResult<T> Success(T value, int statusCode = 200) => new(statusCode, value);
    public static CommandResult<T> BadRequest(string code, string? message = null) => new(400, default, code, message);
    public static CommandResult<T> NotFound(string code = "not_found") => new(404, default, code);
    public static CommandResult<T> Conflict(string code, string? message = null) => new(409, default, code, message);
}
