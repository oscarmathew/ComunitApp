using ComunitApp.Application.Finance;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ComunitApp.Api;

[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/communities/{communityId:guid}/statements/{batchId:guid}/rows/{rowId:guid}/supplier-credits")]
public sealed class SupplierCreditsController(SupplierCreditService service, IAntiforgery antiforgery) : BaseController(antiforgery)
{
    [HttpGet]
    public async Task<IResult> Review(Guid communityId, Guid batchId, Guid rowId, CancellationToken ct,
        [FromQuery] int page = 1, [FromQuery] int pageSize = 10, [FromQuery] string? search = null) =>
        Respond(await service.ReviewAsync(new(communityId, batchId, rowId), new(page, pageSize, search), ct));

    [HttpPost]
    public Task<IResult> Record(Guid communityId, Guid batchId, Guid rowId, SupplierCreditInput input, CancellationToken ct) =>
        ExecuteWriteAsync(() => service.RecordAsync(new(communityId, batchId, rowId), input, ct));

    [HttpPost("{id:guid}/reversals")]
    public Task<IResult> Reverse(Guid communityId, Guid batchId, Guid rowId, Guid id, ReversalInput input, CancellationToken ct) =>
        ExecuteWriteAsync(() => service.ReverseAsync(new(communityId, batchId, rowId), id, input, ct));
}
