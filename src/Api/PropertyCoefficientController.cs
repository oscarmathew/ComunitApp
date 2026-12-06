using ComunitApp.Application.Common;
using ComunitApp.Application.Coefficients;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ComunitApp.Api;

[Authorize]
[Route("api/communities/{communityId:guid}/properties/{propertyId:guid}/coefficient")]
public sealed class PropertyCoefficientController(PropertyCoefficientService service, IAntiforgery antiforgery) : BaseController(antiforgery)
{
    [HttpGet]
    public async Task<IResult> GetAsync(Guid communityId, Guid propertyId, CancellationToken cancellationToken) => Respond(await service.GetAsync(communityId, propertyId, cancellationToken));
    [HttpGet("history")]
    public async Task<IResult> HistoryAsync(Guid communityId, Guid propertyId, CancellationToken cancellationToken, [FromQuery] int page = 1, [FromQuery] int pageSize = 50) =>
        Respond(await service.HistoryAsync(communityId, propertyId, new PageQuery(page, pageSize), cancellationToken));
    [HttpPut]
    public Task<IResult> ChangeAsync(Guid communityId, Guid propertyId, PropertyCoefficientInput input, CancellationToken cancellationToken) =>
        ExecuteWriteAsync(() => service.ChangeAsync(communityId, propertyId, input, cancellationToken), _ => TypedResults.NoContent());
}
