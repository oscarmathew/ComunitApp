using ComunitApp.Application.Communities;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ComunitApp.Api;

[Authorize]
[Route("api/communities")]
public sealed class CommunityController(CommunityService service, IAntiforgery antiforgery)
    : BaseController(antiforgery)
{
    [HttpGet("{communityId:guid}")]
    public async Task<IResult> GetAsync(Guid communityId, CancellationToken cancellationToken) =>
        Respond(await service.GetAsync(communityId, cancellationToken));

    [HttpPost]
    public Task<IResult> CreateAsync(CommunityInput input, CancellationToken cancellationToken) =>
        ExecuteWriteAsync(() => service.CreateAsync(input, cancellationToken),
            value => TypedResults.Created($"/api/communities/{value.Id}", value));

    [HttpPut("{communityId:guid}")]
    public Task<IResult> UpdateAsync(Guid communityId, CommunityInput input, CancellationToken cancellationToken) =>
        ExecuteWriteAsync(() => service.UpdateAsync(communityId, input, cancellationToken),
            _ => TypedResults.NoContent());
}
