using ComunitApp.Application.Finance;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ComunitApp.Api;

[Authorize]
[Route("api/communities/{community:guid}/bank-accounts/{account:guid}/statement-groups")]
public sealed class StatementGroupsController(StatementGroupService service, IAntiforgery csrf) : BaseController(csrf)
{
    [HttpGet]
    public async Task<IResult> Pending(Guid community, Guid account, CancellationToken ct, int page = 1) =>
        Respond(await service.PendingAsync(community, account, page, ct));

    [HttpPost]
    public Task<IResult> Create(Guid community, Guid account, GroupReviewInput input, CancellationToken ct) =>
        ExecuteWriteAsync(() => service.CreateAsync(community, account, input, ct));
}
