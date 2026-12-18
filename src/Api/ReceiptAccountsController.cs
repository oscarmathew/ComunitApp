using ComunitApp.Application.Finance;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ComunitApp.Api;

[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/communities/{community:guid}/receipts/ordinary")]
public sealed class ReceiptAccountsController(ReceiptAccountService service, IAntiforgery csrf) : BaseController(csrf)
{
    [HttpGet("accounts/pending")]
    public async Task<IResult> Pending(Guid community, CancellationToken ct) =>
        Respond(await service.PendingAsync(community, ct));

    [HttpGet("{id:guid}/accounts")]
    public async Task<IResult> History(Guid community, Guid id, CancellationToken ct) =>
        Respond(await service.HistoryAsync(community, id, ct));

    [HttpPost("{id:guid}/accounts")]
    public Task<IResult> Change(Guid community, Guid id, ReceiptAccountInput input, CancellationToken ct) =>
        ExecuteWriteAsync(() => service.ChangeAsync(community, id, input, ct));
}
