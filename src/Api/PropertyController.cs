using ComunitApp.Application.Properties;
using ComunitApp.Application.Common;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ComunitApp.Api;

[Authorize]
[Route("api/communities/{communityId:guid}/properties")]
public sealed class PropertyController(PropertyService service, IAntiforgery antiforgery)
    : BaseController(antiforgery)
{
    [HttpGet]
    public async Task<IResult> ListAsync(Guid communityId, CancellationToken cancellationToken,
        [FromQuery] int page = 1, [FromQuery] int pageSize = 50, [FromQuery] string? search = null, [FromQuery] string? sortBy = null, [FromQuery] bool descending = false, [FromQuery] bool window = false, [FromQuery] bool includeArchived = false) =>
        RespondPage(await service.ListAsync(communityId, cancellationToken, new PageQuery(page, pageSize, search, sortBy, descending, window), includeArchived), window, page, pageSize);

    [HttpGet("{propertyId:guid}")]
    public async Task<IResult> GetAsync(Guid communityId, Guid propertyId, CancellationToken cancellationToken) =>
        Respond(await service.GetAsync(communityId, propertyId, cancellationToken));

    [HttpPost]
    public Task<IResult> CreateAsync(Guid communityId, PropertyInput input, CancellationToken cancellationToken) =>
        ExecuteWriteAsync(() => service.CreateAsync(communityId, input, cancellationToken),
            value => TypedResults.Created($"/api/communities/{communityId}/properties/{value.Id}", value));

    [HttpPut("{propertyId:guid}")]
    public Task<IResult> UpdateAsync(Guid communityId, Guid propertyId, PropertyInput input,
        CancellationToken cancellationToken) =>
        ExecuteWriteAsync(() => service.UpdateAsync(communityId, propertyId, input, cancellationToken),
            _ => TypedResults.NoContent());

    [HttpPost("{propertyId:guid}/archive")]
    public Task<IResult> ArchiveAsync(Guid communityId, Guid propertyId, ArchiveInput input, CancellationToken cancellationToken) =>
        ExecuteWriteAsync(() => service.SetArchivedAsync(communityId, propertyId, true, input, cancellationToken),
            _ => TypedResults.NoContent());

    [HttpPost("{propertyId:guid}/restore")]
    public Task<IResult> RestoreAsync(Guid communityId, Guid propertyId, ArchiveInput input, CancellationToken cancellationToken) =>
        ExecuteWriteAsync(() => service.SetArchivedAsync(communityId, propertyId, false, input, cancellationToken),
            _ => TypedResults.NoContent());
}
