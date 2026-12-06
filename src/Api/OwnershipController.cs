using ComunitApp.Application.Common;
using ComunitApp.Application.Ownerships;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ComunitApp.Api;

[Authorize]
[Route("api/communities/{communityId:guid}/properties/{propertyId:guid}/ownerships")]
public sealed class OwnershipController(OwnershipService service, IAntiforgery antiforgery) : BaseController(antiforgery)
{
    [HttpGet]
    public async Task<IResult> ListAsync(Guid communityId, Guid propertyId, CancellationToken cancellationToken,
        [FromQuery] int page = 1, [FromQuery] int pageSize = 50, [FromQuery] string? search = null, [FromQuery] string? sortBy = null, [FromQuery] bool descending = false, [FromQuery] bool window = false) =>
        RespondPage(await service.ListAsync(communityId, propertyId, new PageQuery(page, pageSize, search, sortBy, descending, window), cancellationToken), window, page, pageSize);

    [HttpGet("{ownershipId:guid}")]
    public async Task<IResult> GetAsync(Guid communityId, Guid propertyId, Guid ownershipId, CancellationToken cancellationToken) =>
        Respond(await service.GetAsync(communityId, propertyId, ownershipId, cancellationToken));

    [HttpPost]
    public Task<IResult> CreateAsync(Guid communityId, Guid propertyId, OwnershipInput input, CancellationToken cancellationToken) =>
        ExecuteWriteAsync(() => service.CreateAsync(communityId, propertyId, input, cancellationToken),
            id => TypedResults.Created($"/api/communities/{communityId}/properties/{propertyId}/ownerships/{id}", new { id }));

    [HttpPut("{ownershipId:guid}/end")]
    public Task<IResult> EndAsync(Guid communityId, Guid propertyId, Guid ownershipId, EndOwnershipInput input,
        CancellationToken cancellationToken) =>
        ExecuteWriteAsync(() => service.EndAsync(communityId, propertyId, ownershipId, input, cancellationToken),
            _ => TypedResults.NoContent());
    [HttpPost("{ownershipId:guid}/corrections")]
    public Task<IResult> CorrectAsync(Guid communityId, Guid propertyId, Guid ownershipId, CorrectOwnershipInput input,
        CancellationToken cancellationToken) =>
        ExecuteWriteAsync(() => service.CorrectAsync(communityId, propertyId, ownershipId, input, cancellationToken),
            id => TypedResults.Created($"/api/communities/{communityId}/properties/{propertyId}/ownerships/{id}", new { id }));

    [HttpGet("corrections")]
    public async Task<IResult> CorrectionsAsync(Guid communityId, Guid propertyId, CancellationToken cancellationToken,
        [FromQuery] int page = 1, [FromQuery] int pageSize = 50) =>
        Respond(await service.CorrectionsAsync(communityId, propertyId, new PageQuery(page, pageSize), cancellationToken));

}
