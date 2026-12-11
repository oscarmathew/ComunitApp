using ComunitApp.Application.Budgets;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ComunitApp.Api;

[Authorize]
[Route("api/communities/{community:guid}/budgets")]
public sealed class BudgetController(BudgetService service, IAntiforgery antiforgery) : BaseController(antiforgery)
{
    [HttpGet]
    public async Task<IResult> ListAsync(Guid community, CancellationToken ct) => Respond(await service.ListAsync(community, ct));

    [HttpGet("{start}/{version:int}")]
    public async Task<IResult> ReadAsync(Guid community, DateOnly start, int version, CancellationToken ct) =>
        Respond(await service.ReadAsync(community, start, version, ct));

    [HttpPut("{start}")]
    public Task<IResult> SaveAsync(Guid community, DateOnly start, DraftBudget draft, CancellationToken ct) =>
        ExecuteWriteAsync(() => service.SaveAsync(community, start, draft, ct));

    [HttpPost("{start}/approvals")]
    public Task<IResult> ApproveAsync(Guid community, DateOnly start, ApproveBudget approval, CancellationToken ct) =>
        ExecuteWriteAsync(() => service.ApproveAsync(community, start, approval, ct));
}
