using ComunitApp.Application.Finance;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ComunitApp.Api;

[Authorize]
[Route("api/communities/{community:guid}/treasury")]
public sealed class TreasuryController(TreasuryService service, IAntiforgery csrf) : BaseController(csrf)
{
    [HttpPost("{account:guid}/closings")]
    public Task<IResult> ConfirmAsync(Guid community, Guid account, ConfirmClosing input, CancellationToken ct) =>
        ExecuteWriteAsync(() => service.ConfirmAsync(community, account, input, ct));

    [HttpGet]
    public async Task<IResult> ListAsync(Guid community, CancellationToken ct, int page = 1) =>
        Respond(await service.ListAsync(community, new(page, 12, IncludeNext: true), ct));
}
