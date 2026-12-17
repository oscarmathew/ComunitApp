using ComunitApp.Application.Collections;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ComunitApp.Api;

[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/communities/{community:guid}/sepa-batches")]
public sealed class SepaBatchesController(SepaBatchPreviewService service, IAntiforgery antiforgery)
    : BaseController(antiforgery)
{
    [HttpGet("preview")]
    public async Task<IResult> Preview(Guid community, [FromQuery] SepaBatchQuery query, CancellationToken ct) =>
        Respond(await service.ReadAsync(community, query, ct));
}
