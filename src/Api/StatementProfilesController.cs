using ComunitApp.Application.Finance;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ComunitApp.Api;

[Authorize]
[Route("api/communities/{communityId:guid}/bank-accounts/{accountId:guid}/statement-profiles")]
public sealed class StatementProfilesController(StatementProfileService profiles, IAntiforgery antiforgery) : BaseController(antiforgery)
{
    [HttpGet]
    public async Task<IResult> List(Guid communityId, Guid accountId, CancellationToken ct,
        [FromQuery] int page = 1, [FromQuery] int pageSize = 10, [FromQuery] string? search = null,
        [FromQuery] string? sortBy = null, [FromQuery] bool descending = false) =>
        Respond(await profiles.ListAsync(communityId, accountId, new(page, pageSize, search, sortBy, descending), ct));
    [HttpGet("{profileId:guid}")]
    public async Task<IResult> Get(Guid communityId, Guid accountId, Guid profileId, CancellationToken ct) =>
        Respond(await profiles.GetAsync(communityId, accountId, profileId, ct));
    [HttpPost]
    public Task<IResult> Create(Guid communityId, Guid accountId, StatementProfileInput input, CancellationToken ct) =>
        ExecuteWriteAsync(() => profiles.CreateAsync(communityId, accountId, input, ct));
}
