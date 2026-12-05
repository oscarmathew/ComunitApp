using ComunitApp.Application.Communities;
using ComunitApp.Application.Identity;
using Microsoft.AspNetCore.Antiforgery;

namespace ComunitApp.Api;

internal static class SessionEndpoints
{
    public static void MapSessionEndpoints(this WebApplication app)
    {
        var session = app.MapGroup("/api/session");
        session.MapGet("/csrf", (HttpContext http, IAntiforgery csrf) =>
            TypedResults.Ok(new CsrfToken(csrf.GetAndStoreTokens(http).RequestToken!)));
        session.MapGet("/capabilities", async (ICurrentAccount current, CancellationToken ct) =>
        {
            var account = await current.GetAsync(ct);
            return TypedResults.Ok(new { canCreateCommunity = account?.IsGlobalAdministrator == true });
        }).RequireAuthorization();
        session.MapGet("/communities", async (CommunityService service, CancellationToken ct) =>
            (await service.ListAsync(ct)).ToHttp()).RequireAuthorization();
        session.MapPost("/login", async (LoginRequest input, HttpContext http,
            IAntiforgery csrf, SessionService service, CancellationToken ct) =>
        {
            if (!await csrf.IsRequestValidAsync(http)) return TypedResults.Problem(statusCode: 400);
            return (await service.LoginAsync(input.Email, input.Password, ct)).ToHttp(_ => TypedResults.NoContent());
        }).RequireRateLimiting("login");
        session.MapPost("/logout", async (HttpContext http, IAntiforgery csrf, SessionService service, CancellationToken ct) =>
        {
            if (!await csrf.IsRequestValidAsync(http)) return TypedResults.Problem(statusCode: 400);
            await service.LogoutAsync(ct);
            return (IResult)TypedResults.NoContent();
        }).RequireAuthorization();
    }

    internal sealed record LoginRequest(string Email, string Password);
    internal sealed record CsrfToken(string Token);
}
