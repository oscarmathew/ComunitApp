using ComunitApp.Application.Collections;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ComunitApp.Api;

[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/communities/{community:guid}")]
public sealed class SepaBatchesController(
    SepaBatchPreviewService service, ReturnRecollectionService recollections, IAntiforgery antiforgery)
    : BaseController(antiforgery)
{
    [HttpGet("sepa-batches/preview")]
    public async Task<IResult> Preview(Guid community, [FromQuery] SepaBatchQuery query, CancellationToken ct) =>
        Respond(await service.ReadAsync(community, query, ct));

    [HttpPost("bank-returns/{bankReturn:guid}/recollection")]
    public Task<IResult> AllowRecollection(Guid community, Guid bankReturn, RecollectionInput input, CancellationToken ct) =>
        ExecuteWriteAsync(() => recollections.RecordAsync(community, bankReturn, input, ct));
}
