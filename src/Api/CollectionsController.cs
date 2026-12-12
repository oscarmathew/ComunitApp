using ComunitApp.Application.Finance;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ComunitApp.Api;

[Authorize]
[Route("api/communities/{communityId:guid}/statements/{batchId:guid}/rows/{rowId:guid}/collections")]
public sealed class CollectionsController(CollectionService service, IAntiforgery antiforgery) : BaseController(antiforgery)
{
    [HttpGet("candidates")]
    public async Task<IResult> Candidates(Guid communityId, Guid batchId, Guid rowId, CancellationToken ct,
        [FromQuery] int page = 1, [FromQuery] int pageSize = 10, [FromQuery] string? search = null) =>
        Respond(await service.CandidatesAsync(new(communityId, batchId, rowId), new(page, pageSize, search), ct));

    [HttpPost]
    public Task<IResult> Allocate(Guid communityId, Guid batchId, Guid rowId, PaymentInput input, CancellationToken ct) =>
        ExecuteWriteAsync(() => service.AllocateAsync(new(communityId, batchId, rowId), input, ct));

    [HttpPost("{allocation:guid}/reversals")]
    public Task<IResult> Reverse(Guid communityId, Guid batchId, Guid rowId, Guid allocation, ReversalInput input, CancellationToken ct) =>
        ExecuteWriteAsync(() => service.ReverseAsync(new(communityId, batchId, rowId), allocation, input, ct));
}
