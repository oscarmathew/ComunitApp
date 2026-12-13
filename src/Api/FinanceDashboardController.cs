using ComunitApp.Application.Finance;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ComunitApp.Api;

[Authorize]
[Route("api/communities/{community:guid}/finance-dashboard")]
public sealed class FinanceDashboardController(FinanceDashboardService service, IAntiforgery csrf) : BaseController(csrf)
{
    [HttpGet]
    public async Task<IResult> ReadAsync(Guid community, CancellationToken ct) =>
        Respond(await service.ReadAsync(community, ct));
}
