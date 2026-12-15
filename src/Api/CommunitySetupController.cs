using ComunitApp.Application.Communities;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ComunitApp.Api;

[Authorize]
[Route("api/communities/{communityId:guid}/setup")]
public sealed class CommunitySetupController(CommunitySetupService service, IAntiforgery antiforgery) : BaseController(antiforgery)
{
    [HttpGet]
    public async Task<IResult> GetAsync(Guid communityId, CancellationToken cancellationToken) =>
        Respond(await service.GetAsync(communityId, cancellationToken));

    [HttpPut]
    public Task<IResult> SaveAsync(Guid communityId, SetupProgressInput input, CancellationToken cancellationToken) =>
        ExecuteWriteAsync(() => service.SaveProgressAsync(communityId, input, cancellationToken), value => TypedResults.Ok(value));

    [HttpPost("activate")]
    public Task<IResult> ActivateAsync(Guid communityId, SetupActivationInput input, CancellationToken cancellationToken) =>
        ExecuteWriteAsync(() => service.ActivateAsync(communityId, input, cancellationToken), value => TypedResults.Ok(value));
}
