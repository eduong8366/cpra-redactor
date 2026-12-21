using Redactor.Application.Common;

namespace Redactor.Api.Common;

internal static class ResultHttpExtensions
{
    public static IResult ToHttpResult<T>(this Result<T> result, Func<T, IResult> onOk) => result.Status switch
    {
        ResultStatus.Ok => onOk(result.Value!),
        ResultStatus.NotFound => TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, title: "Not found"),
        ResultStatus.Conflict when result.Title is not null => TypedResults.Problem(
            statusCode: StatusCodes.Status409Conflict,
            title: result.Title,
            detail: result.Detail),
        ResultStatus.Conflict => TypedResults.Problem(
            statusCode: StatusCodes.Status409Conflict,
            title: "This item was changed by someone else",
            detail: "Reload to see the latest version, then make your change again."),
        ResultStatus.Invalid => TypedResults.ValidationProblem(
            result.Errors.ToDictionary(e => ToCamelCase(e.Key), e => e.Value)),
        _ => throw new InvalidOperationException($"Unhandled result status {result.Status}."),
    };

    private static string ToCamelCase(string name) =>
        name.Length == 0 ? name : char.ToLowerInvariant(name[0]) + name[1..];
}
