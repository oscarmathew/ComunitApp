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
            return TypedResults.ValidationProblem(outcome.ValidationErrors,
                extensions: new Dictionary<string, object?> { ["code"] = "validation.failed" });
        var status = outcome.Error switch
        {
            Failure.Invalid => StatusCodes.Status400BadRequest,
            Failure.Unauthorized => StatusCodes.Status401Unauthorized,
            Failure.Forbidden => StatusCodes.Status403Forbidden,
            Failure.NotFound => StatusCodes.Status404NotFound,
            Failure.Conflict => StatusCodes.Status409Conflict,
            _ => throw new InvalidOperationException("Unknown application failure."),
        };
        return TypedResults.Problem(statusCode: status, extensions: new Dictionary<string, object?>
        {
            ["code"] = outcome.Error switch
            {
                Failure.Invalid => "request.invalid",
                Failure.Unauthorized => "authentication.required",
                Failure.Forbidden => "access.denied",
                Failure.NotFound => "resource.notFound",
                Failure.Conflict => "resource.conflict",
                _ => "request.failed",
            },
        });
    }

    protected static IResult RespondPage<T>(Outcome<IReadOnlyList<T>> outcome, bool window, int page, int pageSize) =>
        Respond(outcome, rows => window ? TypedResults.Ok(PageWindow<T>.From(rows, page, pageSize)) : TypedResults.Ok(rows));

    protected async Task<IResult> ExecuteWriteAsync<T>(
        Func<Task<Outcome<T>>> operation, Func<T, IResult>? success = null)
    {
        if (!await IsCsrfValidAsync())
            return TypedResults.Problem(statusCode: StatusCodes.Status400BadRequest);
        return Respond(await operation(), success);
    }
}
