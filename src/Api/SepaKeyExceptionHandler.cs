using ComunitApp.Infrastructure.Collections;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace ComunitApp.Api;

// A missing or malformed SEPA key is an operator problem: answer with a stable code and no configuration detail.
internal sealed class SepaKeyExceptionHandler(IProblemDetailsService problems, ILogger<SepaKeyExceptionHandler> logger)
    : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext context, Exception exception, CancellationToken ct)
    {
        if (exception is not SepaKeyUnavailableException) return false;
        logger.LogError("The SEPA encryption key is missing or malformed. Check the {Setting} setting.",
            SepaIbanProtection.KeySetting);
        context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
        return await problems.TryWriteAsync(new()
        {
            HttpContext = context,
            ProblemDetails = new ProblemDetails
            {
                Status = StatusCodes.Status503ServiceUnavailable,
                Title = "SEPA encryption is not configured.",
                Extensions = { ["code"] = "sepa.key.unavailable" },
            },
        });
    }
}
