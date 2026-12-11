using ComunitApp.Application.Dues;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ComunitApp.Api;

[Authorize]
[Route("api/communities/{communityId:guid}/dues")]
public sealed class DuesController(DuesPreviewService service, DuesSettingsService settings, IAntiforgery antiforgery) : BaseController(antiforgery)
{
    [HttpGet("settings/{start}/{version:int}")]
    public async Task<IResult> ReadAsync(Guid communityId, DateOnly start, int version, CancellationToken ct) =>
        Respond(await settings.ReadAsync(communityId, start, version, ct));

    [HttpPost("settings")]
    public Task<IResult> SaveAsync(Guid communityId, SaveDuesSettings input, CancellationToken ct) =>
        ExecuteWriteAsync(() => settings.SaveAsync(communityId, input, ct));

    [HttpPost("preview")]
    public Task<IResult> PreviewAsync(Guid communityId, DuesPreviewInput input, CancellationToken ct) =>
        ExecuteWriteAsync(() => service.PreviewAsync(communityId, input, ct));
}
