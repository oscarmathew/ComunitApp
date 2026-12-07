using ComunitApp.Application.Common;
using ComunitApp.Application.Coefficients;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
namespace ComunitApp.Api;

[Authorize]
[Route("api/communities/{communityId:guid}/coefficient-review")]
public sealed class CoefficientReviewController(CoefficientReviewService service, IAntiforgery antiforgery) : BaseController(antiforgery)
{
    [HttpGet]
    public async Task<IResult> GetAsync(Guid communityId, CancellationToken cancellationToken, [FromQuery] int page = 1,
        [FromQuery] int pageSize = 50, [FromQuery] string? search = null, [FromQuery] string? sortBy = null,
        [FromQuery] bool descending = false, [FromQuery] bool pendingOnly = false) =>
        Respond(await service.GetAsync(communityId, new PageQuery(page, pageSize, search, sortBy, descending), pendingOnly, cancellationToken));
}
