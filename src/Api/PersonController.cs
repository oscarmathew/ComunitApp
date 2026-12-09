using ComunitApp.Application.Common;
using ComunitApp.Application.People;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ComunitApp.Api;

[Authorize]
[Route("api/communities/{communityId:guid}/people")]
public sealed class PersonController(PersonService service, PersonOwnershipService ownerships, IAntiforgery antiforgery) : BaseController(antiforgery)
{
    [HttpGet]
    public async Task<IResult> ListAsync(Guid communityId, CancellationToken cancellationToken,
        [FromQuery] int page = 1, [FromQuery] int pageSize = 50, [FromQuery] string? search = null, [FromQuery] string? sortBy = null, [FromQuery] bool descending = false, [FromQuery] bool window = false, [FromQuery] bool includeArchived = false) =>
        RespondPage(await service.ListAsync(communityId, new PageQuery(page, pageSize, search, sortBy, descending, window), cancellationToken, includeArchived), window, page, pageSize);

    [HttpPost("{personId:guid}/archive")]
    public Task<IResult> ArchiveAsync(Guid communityId, Guid personId, ArchiveInput input, CancellationToken cancellationToken) =>
        ExecuteWriteAsync(() => service.SetArchivedAsync(communityId, personId, true, input, cancellationToken),
            _ => TypedResults.NoContent());

    [HttpPost("{personId:guid}/restore")]
    public Task<IResult> RestoreAsync(Guid communityId, Guid personId, ArchiveInput input, CancellationToken cancellationToken) =>
        ExecuteWriteAsync(() => service.SetArchivedAsync(communityId, personId, false, input, cancellationToken),
            _ => TypedResults.NoContent());

    [HttpGet("{personId:guid}")]
    public async Task<IResult> GetAsync(Guid communityId, Guid personId, CancellationToken cancellationToken) =>
        Respond(await service.GetAsync(communityId, personId, cancellationToken));

    [HttpPost]
    public Task<IResult> CreateAsync(Guid communityId, PersonInput input, CancellationToken cancellationToken) =>
        ExecuteWriteAsync(() => service.CreateAsync(communityId, input, cancellationToken),
            person => TypedResults.Created($"/api/communities/{communityId}/people/{person.Id}", person));

    [HttpPut("{personId:guid}")]
    public Task<IResult> UpdateAsync(Guid communityId, Guid personId, PersonInput input, CancellationToken cancellationToken) =>
        ExecuteWriteAsync(() => service.UpdateAsync(communityId, personId, input, cancellationToken),
            _ => TypedResults.NoContent());
    [HttpGet("{personId:guid}/ownerships")]
    public async Task<IResult> OwnershipsAsync(Guid communityId, Guid personId, CancellationToken cancellationToken,
        [FromQuery] int page = 1, [FromQuery] int pageSize = 50, [FromQuery] string? search = null, [FromQuery] string? sortBy = null, [FromQuery] bool descending = false, [FromQuery] bool window = false) =>
        RespondPage(await ownerships.ListAsync(communityId, personId, new PageQuery(page, pageSize, search, sortBy, descending, window), cancellationToken), window, page, pageSize);

}
