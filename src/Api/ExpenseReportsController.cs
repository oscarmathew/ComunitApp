using ComunitApp.Application.Finance;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ComunitApp.Api;

[Authorize]
[Route("api/communities/{communityId:guid}/expense-report")]
public sealed class ExpenseReportsController(ExpenseReportService reports, IAntiforgery antiforgery) : BaseController(antiforgery)
{
    [HttpGet]
    public async Task<IResult> Get(Guid communityId, CancellationToken ct, [FromQuery] DateOnly? from = null, [FromQuery] DateOnly? to = null,
        [FromQuery] string? search = null, [FromQuery] int page = 1, [FromQuery] int pageSize = 50,
        [FromQuery] string? sortBy = null, [FromQuery] bool descending = true)
    {
        Response.Headers.CacheControl = "no-store";
        return Respond(await reports.ReadAsync(communityId, new(from, to, search, page, pageSize, sortBy, descending), ct));
    }
    [HttpGet("export")]
    public async Task<IResult> Export(Guid communityId, CancellationToken ct, [FromQuery] DateOnly? from = null, [FromQuery] DateOnly? to = null,
        [FromQuery] string? search = null, [FromQuery] string? sortBy = null, [FromQuery] bool descending = true)
    {
        Response.Headers.CacheControl = "no-store";
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        return Respond(await reports.ExportAsync(communityId, new(from, to, search, SortBy: sortBy, Descending: descending), ct),
            file => TypedResults.File(file.Content, file.ContentType, file.FileName));
    }
}
