using ComunitApp.Application.Finance;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ComunitApp.Api;

[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/communities/{community:guid}/financial-years/{start}")]
public sealed class YearEndController(YearEndService service, YearEndExportService exports, IAntiforgery csrf) : BaseController(csrf)
{
    [HttpGet("review")]
    public async Task<IResult> Review(Guid community, DateOnly start, CancellationToken ct) =>
        Respond(await service.ReviewAsync(community, start, ct));

    [HttpGet("export")]
    public async Task<IResult> Export(Guid community, DateOnly start, CancellationToken ct)
    {
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        return Respond(await exports.ExportAsync(community, start, ct),
            file => TypedResults.File(file.Content, "application/zip", file.FileName));
    }

    [HttpPost("close")]
    public Task<IResult> Close(Guid community, DateOnly start, CloseYear input, CancellationToken ct) =>
        ExecuteWriteAsync(() => service.CloseAsync(community, start, input, ct));
}
