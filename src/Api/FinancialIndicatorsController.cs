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
}
