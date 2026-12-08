using ComunitApp.Application.Common;
using ComunitApp.Application.Identity;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
namespace ComunitApp.Api;

[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/communities/{communityId:guid}/users")]
public sealed class CommunityUsersController(CommunityUserService users, IAntiforgery antiforgery) : BaseController(antiforgery)
{
    [HttpGet]
    public async Task<IResult> List(Guid communityId, CancellationToken ct, [FromQuery] int page = 1, [FromQuery] int pageSize = 50,
        [FromQuery] string? search = null, [FromQuery] string? sortBy = null, [FromQuery] bool descending = false) =>
        Respond(await users.ListAsync(communityId, new(page, pageSize, search, sortBy, descending), ct));
    [HttpGet("{personId:guid}")]
    public async Task<IResult> Get(Guid communityId, Guid personId, CancellationToken ct) => Respond(await users.GetAsync(communityId, personId, ct));
    [HttpPut("{personId:guid}")]
    public Task<IResult> Change(Guid communityId, Guid personId, CommunityUserChange input, CancellationToken ct) => ExecuteWriteAsync(() => users.ChangeAsync(communityId, personId, input, ct));
    [HttpPost("{personId:guid}/invitations/{invitationId:guid}/revoke")]
    public Task<IResult> Revoke(Guid communityId, Guid personId, Guid invitationId, InvitationRevoke input, CancellationToken ct) => ExecuteWriteAsync(() => users.RevokeAsync(communityId, personId, invitationId, input, ct));
    [HttpGet("{personId:guid}/history")]
    public async Task<IResult> History(Guid communityId, Guid personId, CancellationToken ct, [FromQuery] int page = 1, [FromQuery] int pageSize = 50) => Respond(await users.HistoryAsync(communityId, personId, new(page, pageSize), ct));
}
