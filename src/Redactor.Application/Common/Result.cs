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
    internal Result(ResultStatus status, T? value, IReadOnlyDictionary<string, string[]>? errors)
    {
        Status = status;
        Value = value;
        Errors = errors ?? new Dictionary<string, string[]>();
    }

    public ResultStatus Status { get; }

    public T? Value { get; }

    public IReadOnlyDictionary<string, string[]> Errors { get; }
}

public static class Result
{
    public static Result<T> Ok<T>(T value) => new(ResultStatus.Ok, value, null);

    public static Result<T> NotFound<T>() => new(ResultStatus.NotFound, default, null);

    public static Result<T> Conflict<T>() => new(ResultStatus.Conflict, default, null);

    public static Result<T> Invalid<T>(IReadOnlyDictionary<string, string[]> errors) => new(ResultStatus.Invalid, default, errors);
}
