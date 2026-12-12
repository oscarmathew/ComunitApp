using ComunitApp.Application.Common;
using ComunitApp.Application.Contacts;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ComunitApp.Api;

[Authorize]
[Route("api/communities/{communityId:guid}/contacts")]
public sealed class ContactController(ContactService service, IAntiforgery antiforgery) : BaseController(antiforgery)
{
    [HttpGet]
    public async Task<IResult> ListAsync(Guid communityId, CancellationToken cancellationToken,
        [FromQuery] int page = 1, [FromQuery] int pageSize = 50, [FromQuery] string? search = null,
        [FromQuery] string? sortBy = null, [FromQuery] bool descending = false, [FromQuery] bool window = false,
        [FromQuery] bool includeArchived = false, [FromQuery] bool preferredOnly = false) =>
        RespondPage(await service.ListAsync(communityId, new PageQuery(page, pageSize, search, sortBy, descending, window),
            includeArchived, preferredOnly, cancellationToken), window, page, pageSize);

    [HttpGet("{contactId:guid}")]
    public async Task<IResult> GetAsync(Guid communityId, Guid contactId, CancellationToken cancellationToken) =>
        Respond(await service.GetAsync(communityId, contactId, cancellationToken));

    [HttpPost]
    public Task<IResult> CreateAsync(Guid communityId, ContactInput input, CancellationToken cancellationToken) =>
        ExecuteWriteAsync(() => service.CreateAsync(communityId, input, cancellationToken),
            value => TypedResults.Created($"/api/communities/{communityId}/contacts/{value.Id}", value));

    [HttpPut("{contactId:guid}")]
    public Task<IResult> UpdateAsync(Guid communityId, Guid contactId, ContactInput input, CancellationToken cancellationToken) =>
        ExecuteWriteAsync(() => service.UpdateAsync(communityId, contactId, input, cancellationToken), _ => TypedResults.NoContent());

    [HttpPost("{contactId:guid}/archive")]
    public Task<IResult> ArchiveAsync(Guid communityId, Guid contactId, ArchiveInput input, CancellationToken cancellationToken) =>
        ExecuteWriteAsync(() => service.SetArchivedAsync(communityId, contactId, true, input, cancellationToken),
            _ => TypedResults.NoContent());

    [HttpPost("{contactId:guid}/preferred")]
    public Task<IResult> SetPreferredAsync(Guid communityId, Guid contactId, ContactPreferenceInput input,
        CancellationToken cancellationToken) =>
        ExecuteWriteAsync(() => service.SetPreferredAsync(communityId, contactId, input.Preferred, input.Version, cancellationToken),
            _ => TypedResults.NoContent());

    [HttpPost("{contactId:guid}/restore")]
    public Task<IResult> RestoreAsync(Guid communityId, Guid contactId, ArchiveInput input, CancellationToken cancellationToken) =>
        ExecuteWriteAsync(() => service.SetArchivedAsync(communityId, contactId, false, input, cancellationToken),
            _ => TypedResults.NoContent());
}
