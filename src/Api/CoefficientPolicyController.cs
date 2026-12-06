using ComunitApp.Application.Common;
using ComunitApp.Application.Coefficients;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ComunitApp.Api;

[Authorize]
[Route("api/communities/{communityId:guid}/coefficient-policy")]
public sealed class CoefficientPolicyController(CoefficientPolicyService service, IAntiforgery antiforgery) : BaseController(antiforgery)
{
    [HttpGet]
    public async Task<IResult> GetAsync(Guid communityId, CancellationToken cancellationToken) => Respond(await service.GetAsync(communityId, cancellationToken));

    [HttpGet("history")]
    public async Task<IResult> HistoryAsync(Guid communityId, CancellationToken cancellationToken, [FromQuery] int page = 1, [FromQuery] int pageSize = 50) =>
        Respond(await service.HistoryAsync(communityId, new PageQuery(page, pageSize), cancellationToken));

    [HttpPut]
    public Task<IResult> ChangeAsync(Guid communityId, CoefficientPolicyInput input, CancellationToken cancellationToken) =>
        ExecuteWriteAsync(() => service.ChangeAsync(communityId, input, cancellationToken), _ => TypedResults.NoContent());
}
