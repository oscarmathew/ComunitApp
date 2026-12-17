using ComunitApp.Application.Common;
using ComunitApp.Application.Finance;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ComunitApp.Api;

[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/communities/{community:guid}/financial-indicators")]
public sealed class FinancialIndicatorsController(FinancialIndicatorService service, IAntiforgery csrf) : BaseController(csrf)
{
    [HttpGet]
    public async Task<IResult> Read(Guid community, [FromQuery] DateOnly? start, CancellationToken ct) =>
        Respond(await service.ReadAsync(community, start, ct));

    [HttpGet("rows")]
    public async Task<IResult> Rows(Guid community, [FromQuery] Guid account, [FromQuery] IndicatorRowKind kind,
        CancellationToken ct, [FromQuery] DateOnly? start = null, [FromQuery] int page = 1, [FromQuery] int pageSize = 50) =>
        Respond(await service.RowsAsync(community, account, start, kind, new(page, pageSize), ct));
}
