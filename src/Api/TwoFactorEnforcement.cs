using ComunitApp.Application.Identity;

namespace ComunitApp.Api;

public static class TwoFactorEnforcement
{
    // Accounts that must use two-factor authentication can only reach the session endpoints until they enable it.
    public static IApplicationBuilder UseTwoFactorEnforcement(this IApplicationBuilder app) =>
        app.Use(async (context, next) =>
        {
            var path = context.Request.Path;
            if (context.User.Identity?.IsAuthenticated == true && path.StartsWithSegments("/api")
                && !path.StartsWithSegments("/api/session"))
            {
                var current = context.RequestServices.GetRequiredService<ICurrentAccount>();
                if (current.UserId is { } userId)
                {
                    var status = await context.RequestServices.GetRequiredService<ITwoFactorAccounts>()
                        .GetStatusAsync(userId, context.RequestAborted);
                    if (status is { Required: true, Enabled: false })
                    {
                        await Results.Problem(statusCode: StatusCodes.Status403Forbidden,
                            extensions: new Dictionary<string, object?> { ["code"] = "twoFactor.setupRequired" })
                            .ExecuteAsync(context);
                        return;
                    }
                }
            }

            await next(context);
        });
}
