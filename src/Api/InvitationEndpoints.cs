using ComunitApp.Application.Invitations;
using Microsoft.AspNetCore.Antiforgery;

namespace ComunitApp.Api;

internal static class InvitationEndpoints
{
    public static void MapInvitationEndpoints(this WebApplication app)
    {
        app.MapPost("/api/communities/{communityId:guid}/invitations", async (
            Guid communityId, IssueRequest input, HttpContext http, IAntiforgery csrf,
            InvitationService service, CancellationToken ct) =>
        {
            if (!await csrf.IsRequestValidAsync(http)) return TypedResults.Problem(statusCode: 400);
            http.Response.Headers.CacheControl = "no-store";
            return (await service.IssueAsync(communityId, input.Email, ct)).ToHttp();
        }).RequireAuthorization();
        app.MapPost("/api/invitations/accept", async (
            AcceptRequest input, HttpContext http, IAntiforgery csrf, InvitationService service, CancellationToken ct) =>
        {
            if (!await csrf.IsRequestValidAsync(http)) return TypedResults.Problem(statusCode: 400);
            return (await service.AcceptAsync(input.Token, input.Password, ct)).ToHttp(_ => TypedResults.NoContent());
        }).RequireRateLimiting("login");
    }

    internal sealed record IssueRequest(string? Email);
    internal sealed record AcceptRequest(string? Token, string? Password);
}
