using ComunitApp.Application.Finance;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ComunitApp.Api;

[Authorize]
[Route("api/communities/{community:guid}/statements/{batch:guid}/rows/{row:guid}/expense-payments")]
public sealed class ExpensePaymentsController(ExpensePaymentService service, IAntiforgery csrf) : BaseController(csrf)
{
    [HttpGet]
    public async Task<IResult> Read(Guid community, Guid batch, Guid row, CancellationToken ct,
        int page = 1, string? search = null) =>
        Respond(await service.ReadAsync(new(community, batch, row), new(page, 10, search), ct));

    [HttpPost]
    public Task<IResult> Pay(Guid community, Guid batch, Guid row, ExpensePaymentInput input, CancellationToken ct) =>
        ExecuteWriteAsync(() => service.PayAsync(new(community, batch, row), input, ct));

    [HttpPost("{payment:guid}/reversals")]
    public Task<IResult> Reverse(Guid community, Guid batch, Guid row, Guid payment, ReversalInput input, CancellationToken ct) =>
        ExecuteWriteAsync(() => service.ReverseAsync(new(community, batch, row), payment, input, ct));
}
