using ComunitApp.Application.Dues;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ComunitApp.Api;

[Authorize]
[Route("api/communities/{communityId:guid}/dues")]
public sealed class DuesController(MonthlyDuesService service, DuesSettingsService settings, IAntiforgery antiforgery) : BaseController(antiforgery)
{
    [HttpGet("settings/{start}/{version:int}")]
    public async Task<IResult> ReadAsync(Guid communityId, DateOnly start, int version, CancellationToken ct) =>
        Respond(await settings.ReadAsync(communityId, start, version, ct));

    [HttpPost("settings")]
    public Task<IResult> SaveAsync(Guid communityId, SaveDuesSettings input, CancellationToken ct) =>
        ExecuteWriteAsync(() => settings.SaveAsync(communityId, input, ct));

    [HttpGet("months")]
    public async Task<IResult> ListAsync(Guid communityId, CancellationToken ct) =>
        Respond(await service.ListAsync(communityId, ct));

    [HttpGet("months/{id:guid}")]
    public async Task<IResult> MonthAsync(Guid communityId, Guid id, CancellationToken ct) =>
        Respond(await service.ReadAsync(communityId, id, ct));

    [HttpPost("months/{id:guid}/receipts")]
    public Task<IResult> IssueReceiptsAsync(Guid communityId, Guid id, CancellationToken ct) =>
        ExecuteWriteAsync(() => service.IssueReceiptsAsync(communityId, id, ct));

    [HttpPost("months/review")]
    public Task<IResult> ReviewAsync(Guid communityId, DueMonthInput input, CancellationToken ct) =>
        ExecuteWriteAsync(() => service.ReviewAsync(communityId, input, ct));

    [HttpPost("months")]
    public Task<IResult> ConfirmAsync(Guid communityId, ConfirmDueMonth input, CancellationToken ct) =>
        ExecuteWriteAsync(() => service.ConfirmAsync(communityId, input, ct));

    [HttpPost("draft-impact")]
    public Task<IResult> DraftImpactAsync(Guid communityId, DraftDueInput input, CancellationToken ct) =>
        ExecuteWriteAsync(() => service.DraftImpactAsync(communityId, input, ct));

    [HttpPost("preview")]
    public Task<IResult> PreviewAsync(Guid communityId, DuesPreviewInput input, CancellationToken ct) =>
        ExecuteWriteAsync(() => service.PreviewAsync(communityId, input, ct));
}
