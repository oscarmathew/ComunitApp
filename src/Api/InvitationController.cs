using ComunitApp.Application.Invitations;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace ComunitApp.Api;

public sealed class InvitationController(InvitationService service, IAntiforgery antiforgery)
    : BaseController(antiforgery)
{
    [Authorize]
    [HttpPost("api/communities/{communityId:guid}/invitations")]
    public Task<IResult> IssueAsync(Guid communityId, IssueRequest input, CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        return ExecuteWriteAsync(() => service.IssueAsync(communityId, input.PersonId, input.Email, cancellationToken));
    }

    [HttpPost("api/invitations/accept")]
    [EnableRateLimiting("login")]
    public Task<IResult> AcceptAsync(AcceptRequest input, CancellationToken cancellationToken) =>
        ExecuteWriteAsync(() => service.AcceptAsync(input.Token, input.Password, cancellationToken),
            _ => TypedResults.NoContent());

    public sealed record IssueRequest(Guid PersonId, string? Email);
    public sealed record AcceptRequest(string? Token, string? Password);
}
