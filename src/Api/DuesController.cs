using ComunitApp.Application.Dues;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ComunitApp.Api;

[Authorize]
[Route("api/communities/{communityId:guid}/dues")]
public sealed class DuesController(DuesPreviewService service, IAntiforgery antiforgery) : BaseController(antiforgery)
{
    [HttpPost("preview")]
    public Task<IResult> PreviewAsync(Guid communityId, DuesPreviewInput input, CancellationToken ct) =>
        ExecuteWriteAsync(() => service.PreviewAsync(communityId, input, ct));
}
