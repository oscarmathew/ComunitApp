using ComunitApp.Application.Common;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Mvc;

namespace ComunitApp.Api;

[ApiController]
public abstract class BaseController(IAntiforgery antiforgery) : ControllerBase
{
    protected IAntiforgery CsrfService { get; } = antiforgery;
    protected Task<bool> IsCsrfValidAsync() => CsrfService.IsRequestValidAsync(HttpContext);

    protected static IResult Respond<T>(Outcome<T> outcome, Func<T, IResult>? success = null)
    {
        if (outcome.Error is null)
            return success is null ? TypedResults.Ok(outcome.Value) : success(outcome.Value!);
        if (outcome.ValidationErrors is not null)
            return TypedResults.ValidationProblem(outcome.ValidationErrors);
        var status = outcome.Error switch
        {
            Failure.Invalid => StatusCodes.Status400BadRequest,
            Failure.Unauthorized => StatusCodes.Status401Unauthorized,
            Failure.Forbidden => StatusCodes.Status403Forbidden,
            Failure.NotFound => StatusCodes.Status404NotFound,
            Failure.Conflict => StatusCodes.Status409Conflict,
            _ => throw new InvalidOperationException("Unknown application failure."),
        };
        return TypedResults.Problem(statusCode: status);
    }

    protected async Task<IResult> ExecuteWriteAsync<T>(
        Func<Task<Outcome<T>>> operation, Func<T, IResult>? success = null)
    {
        if (!await IsCsrfValidAsync())
            return TypedResults.Problem(statusCode: StatusCodes.Status400BadRequest);
        return Respond(await operation(), success);
    }
}
