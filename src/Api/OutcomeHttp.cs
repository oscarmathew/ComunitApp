using ComunitApp.Application.Common;

namespace ComunitApp.Api;

internal static class OutcomeHttp
{
    public static IResult ToHttp<T>(this Outcome<T> outcome, Func<T, IResult>? success = null)
    {
        if (outcome.Error is null) return success is null ? TypedResults.Ok(outcome.Value) : success(outcome.Value!);
        if (outcome.ValidationErrors is not null) return TypedResults.ValidationProblem(outcome.ValidationErrors);
        var status = outcome.Error switch
        {
            Failure.Invalid => 400,
            Failure.Unauthorized => 401,
            Failure.Forbidden => 403,
            Failure.NotFound => 404,
            Failure.Conflict => 409,
            _ => throw new InvalidOperationException("Unknown application failure."),
        };
        return TypedResults.Problem(statusCode: status);
    }
}
