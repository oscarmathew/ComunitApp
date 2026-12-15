using ComunitApp.Application.Finance;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ComunitApp.Api;

[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/communities/{community:guid}/financial-years/{start}")]
public sealed class YearEndController(YearEndService service, IAntiforgery csrf) : BaseController(csrf)
{
    [HttpGet("review")]
    public async Task<IResult> Review(Guid community, DateOnly start, CancellationToken ct) =>
        Respond(await service.ReviewAsync(community, start, ct));

    [HttpPost("close")]
    public Task<IResult> Close(Guid community, DateOnly start, CloseYear input, CancellationToken ct) =>
        ExecuteWriteAsync(() => service.CloseAsync(community, start, input, ct));
}
