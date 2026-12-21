namespace Redactor.Application.Common;

public enum ResultStatus
{
    Ok,
    NotFound,
    Conflict,
    Invalid,
}

/// <summary>Outcome of a use case, mapped to an HTTP response by the API.</summary>
public sealed class Result<T>
{
    internal Result(ResultStatus status, T? value, IReadOnlyDictionary<string, string[]>? errors, string? title = null, string? detail = null)
    {
        Status = status;
        Value = value;
        Errors = errors ?? new Dictionary<string, string[]>();
        Title = title;
        Detail = detail;
    }

    public ResultStatus Status { get; }

    public T? Value { get; }

    public IReadOnlyDictionary<string, string[]> Errors { get; }

    /// <summary>For Conflict: a title other than the default concurrency message.</summary>
    public string? Title { get; }

    public string? Detail { get; }
}

public static class Result
{
    public static Result<T> Ok<T>(T value) => new(ResultStatus.Ok, value, null);

    public static Result<T> NotFound<T>() => new(ResultStatus.NotFound, default, null);

    /// <summary>With no title, a concurrency conflict ("changed by someone else").</summary>
    public static Result<T> Conflict<T>(string? title = null, string? detail = null) =>
        new(ResultStatus.Conflict, default, null, title, detail);

    public static Result<T> Invalid<T>(IReadOnlyDictionary<string, string[]> errors) => new(ResultStatus.Invalid, default, errors);

    public static Result<T> Invalid<T>(string field, string message) =>
        new(ResultStatus.Invalid, default, new Dictionary<string, string[]> { [field] = [message] });
}
