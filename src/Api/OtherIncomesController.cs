using ComunitApp.Application.Finance;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ComunitApp.Api;

[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/communities/{communityId:guid}/statements/{batchId:guid}/rows/{rowId:guid}/other-incomes")]
public sealed class OtherIncomesController(OtherIncomeService service, IAntiforgery antiforgery) : BaseController(antiforgery)
{
    [HttpGet]
    public async Task<IResult> Review(Guid communityId, Guid batchId, Guid rowId, CancellationToken ct) =>
        Respond(await service.ReviewAsync(new(communityId, batchId, rowId), ct));

    [HttpPost]
    public Task<IResult> Record(Guid communityId, Guid batchId, Guid rowId, OtherIncomeInput input, CancellationToken ct) =>
        ExecuteWriteAsync(() => service.RecordAsync(new(communityId, batchId, rowId), input, ct));

    [HttpPost("{id:guid}/reversals")]
    public Task<IResult> Reverse(Guid communityId, Guid batchId, Guid rowId, Guid id, ReversalInput input, CancellationToken ct) =>
        ExecuteWriteAsync(() => service.ReverseAsync(new(communityId, batchId, rowId), id, input, ct));
}
