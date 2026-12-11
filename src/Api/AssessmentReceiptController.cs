using ComunitApp.Application.Assessments;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ComunitApp.Api;

[Authorize]
[Route("api/communities/{community:guid}/properties/{property:guid}/assessment-receipts")]
public sealed class AssessmentReceiptController(ReceiptService service, IAntiforgery csrf) : BaseController(csrf)
{
    [HttpGet]
    public async Task<IResult> ListAsync(Guid community, Guid property, CancellationToken ct) => Respond(await service.ListAsync(community, property, ct));
    [HttpGet("payers")]
    public async Task<IResult> OptionsAsync(Guid community, Guid property, [FromQuery] DateOnly due, CancellationToken ct) => Respond(await service.OptionsAsync(community, property, due, ct));
    [HttpPost]
    public Task<IResult> IssueAsync(Guid community, Guid property, ReceiptInput input, CancellationToken ct) =>
        ExecuteWriteAsync(() => service.RecordAsync(community, property, null, input, ct));
    [HttpPost("agreements/{agreement:guid}/installments/{number:int:min(1)}")]
    public Task<IResult> IssueInstallmentAsync(Guid community, Guid property, Guid agreement, int number, InstallmentPayerInput input, CancellationToken ct) =>
        ExecuteWriteAsync(() => service.IssueInstallmentAsync(community, property, agreement, number, input.OwnershipId, ct));

    [HttpPost("{receipt:guid}/corrections")]
    public Task<IResult> CorrectAsync(Guid community, Guid property, Guid receipt, ReceiptInput input, CancellationToken ct) =>
        ExecuteWriteAsync(() => service.RecordAsync(community, property, receipt, input, ct));
}
