using ComunitApp.Application.Collections;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ComunitApp.Api;

[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/communities/{community:guid}")]
public sealed class SepaBatchesController(
    SepaBatchPreviewService service, SepaBatchService batches, SepaFileService files, ReturnRecollectionService recollections,
    IAntiforgery antiforgery)
    : BaseController(antiforgery)
{
    [HttpGet("sepa-batches/preview")]
    public async Task<IResult> Preview(Guid community, [FromQuery] SepaBatchQuery query, CancellationToken ct) =>
        Respond(await service.ReadAsync(community, query, ct));

    [HttpGet("sepa-batches")]
    public async Task<IResult> List(Guid community, CancellationToken ct) =>
        Respond(await batches.ListAsync(community, ct));

    [HttpGet("sepa-batches/{batch:guid}")]
    public async Task<IResult> Read(Guid community, Guid batch, CancellationToken ct) =>
        Respond(await batches.ReadAsync(community, batch, ct));

    [HttpPost("sepa-batches")]
    public Task<IResult> Save(Guid community, SepaBatchInput input, CancellationToken ct) =>
        ExecuteWriteAsync(() => batches.SaveAsync(community, input, ct));

    [HttpPost("sepa-batches/{batch:guid}/cancellations")]
    public Task<IResult> Cancel(Guid community, Guid batch, SepaBatchCancellationInput input, CancellationToken ct) =>
        ExecuteWriteAsync(() => batches.CancelAsync(community, batch, input, ct));

    [HttpPost("sepa-batches/{batch:guid}/orders/{line:guid}/events")]
    public Task<IResult> RecordOrder(Guid community, Guid batch, Guid line, SepaOrderInput input, CancellationToken ct) =>
        ExecuteWriteAsync(() => batches.RecordOrderAsync(community, batch, line, input, ct));

    [HttpPost("sepa-batches/{batch:guid}/closures")]
    public Task<IResult> Close(Guid community, Guid batch, SepaCloseInput input, CancellationToken ct) =>
        ExecuteWriteAsync(() => batches.CloseAsync(community, batch, input, ct));

    [HttpPost("sepa-batches/{batch:guid}/bank-events")]
    public Task<IResult> RecordBankEvent(Guid community, Guid batch, SepaBankInput input, CancellationToken ct) =>
        ExecuteWriteAsync(() => batches.RecordBankEventAsync(community, batch, input, ct));

    [HttpPost("sepa-batches/{batch:guid}/generation")]
    public Task<IResult> Generate(Guid community, Guid batch, GenerateSepaFile input, CancellationToken ct) =>
        ExecuteWriteAsync(() => files.GenerateAsync(community, batch, input, ct));

    [HttpPost("sepa-batches/{batch:guid}/downloads")]
    public Task<IResult> Download(Guid community, Guid batch, CancellationToken ct)
    {
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        return ExecuteWriteAsync(() => files.DownloadAsync(community, batch, ct),
            bytes => TypedResults.File(bytes, "application/xml", $"sepa-{batch:N}.xml"));
    }

    [HttpPost("bank-returns/{bankReturn:guid}/recollection")]
    public Task<IResult> AllowRecollection(Guid community, Guid bankReturn, RecollectionInput input, CancellationToken ct) =>
        ExecuteWriteAsync(() => recollections.RecordAsync(community, bankReturn, input, ct));
}
