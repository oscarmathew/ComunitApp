using ComunitApp.Application.Identity;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
namespace ComunitApp.Api;

[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/platform/communities/{communityId:guid}/administrators")]
public sealed class CommunityAdministratorsController(CommunityAdministratorService service, IAntiforgery antiforgery) : BaseController(antiforgery)
{
    [HttpGet]
    public async Task<IResult> List(Guid communityId, CancellationToken ct, [FromQuery] int page = 1, [FromQuery] int pageSize = 50,
        [FromQuery] string? search = null, [FromQuery] string? sortBy = null, [FromQuery] bool descending = false) =>
        Respond(await service.ListAsync(communityId, new(page, pageSize, search, sortBy, descending), ct));
    [HttpGet("{personId:guid}")]
    public async Task<IResult> Get(Guid communityId, Guid personId, CancellationToken ct) => Respond(await service.GetAsync(communityId, personId, ct));
    [HttpPut("{personId:guid}")]
    public Task<IResult> Change(Guid communityId, Guid personId, CommunityAdministratorChange input, CancellationToken ct) =>
        ExecuteWriteAsync(() => service.ChangeAsync(communityId, personId, input, ct));
}
