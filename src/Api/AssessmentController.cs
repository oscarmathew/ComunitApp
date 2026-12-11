using ComunitApp.Application.Assessments;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ComunitApp.Api;

[Authorize]
[Route("api/communities/{communityId:guid}/assessments")]
public sealed class AssessmentController(AssessmentPreviewService service, AssessmentAgreementService agreements, IAntiforgery antiforgery) : BaseController(antiforgery)
{
    [HttpGet("agreements")]
    public async Task<IResult> ListAsync(Guid communityId, CancellationToken ct, [FromQuery] int page = 1) =>
        Respond(await agreements.ListAsync(communityId, page, ct));

    [HttpGet("agreements/{id:guid}")]
    public async Task<IResult> GetAsync(Guid communityId, Guid id, CancellationToken ct) => Respond(await agreements.GetAsync(communityId, id, ct));

    [HttpPost("agreements/{id:guid}/installments")]
    public Task<IResult> GenerateAsync(Guid communityId, Guid id, CancellationToken ct) =>
        ExecuteWriteAsync(() => agreements.GenerateAsync(communityId, id, ct));

    [HttpGet("agreements/{id:guid}/installments/{number:int:min(1)}")]
    public async Task<IResult> InstallmentAsync(Guid communityId, Guid id, int number, CancellationToken ct) =>
        Respond(await agreements.InstallmentAsync(communityId, id, number, ct));

    [HttpPost("agreements")]
    public Task<IResult> ConfirmAsync(Guid communityId, AgreementInput input, CancellationToken ct) =>
        ExecuteWriteAsync(() => agreements.ConfirmAsync(communityId, input, ct));

    [HttpPost("preview")]
    public Task<IResult> PreviewAsync(Guid communityId, AssessmentPreviewInput input, CancellationToken ct) =>
        ExecuteWriteAsync(() => service.PreviewAsync(communityId, input, ct));
}
