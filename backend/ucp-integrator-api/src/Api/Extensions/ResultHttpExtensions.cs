using UcpIntegrator.BuildingBlocks.Results;

namespace UcpIntegrator.Api.Extensions;

public static class ResultHttpExtensions
{
    extension(Result result)
    {
        public IResult ToHttpResult() => result.IsSuccess ? TypedResults.NoContent() : ToProblem(result.Error);
    }

    extension<T>(Result<T> result)
    {
        public IResult ToHttpResult(Func<T, IResult> onSuccess) =>
            result.IsSuccess ? onSuccess(result.Value) : ToProblem(result.Error);
    }

    public static IResult ToProblem(Error error) => TypedResults.Problem(
        title: error.Message,
        statusCode: error.Type switch
        {
            ErrorType.Validation => StatusCodes.Status400BadRequest,
            ErrorType.NotFound => StatusCodes.Status404NotFound,
            ErrorType.Conflict => StatusCodes.Status409Conflict,
            ErrorType.Unauthorized => StatusCodes.Status401Unauthorized,
            _ => StatusCodes.Status500InternalServerError,
        },
        extensions: new Dictionary<string, object?> { ["code"] = error.Code });
}
