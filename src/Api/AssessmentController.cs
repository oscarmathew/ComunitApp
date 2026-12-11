using ComunitApp.Application.Assessments;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ComunitApp.Api;

[Authorize]
[Route("api/communities/{communityId:guid}/assessments")]
public sealed class AssessmentController(AssessmentPreviewService service, IAntiforgery antiforgery) : BaseController(antiforgery)
{
    [HttpPost("preview")]
    public Task<IResult> PreviewAsync(Guid communityId, AssessmentPreviewInput input, CancellationToken ct) =>
        ExecuteWriteAsync(() => service.PreviewAsync(communityId, input, ct));
}
