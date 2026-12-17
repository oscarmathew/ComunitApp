using System.Text.Json;
using ComunitApp.Application.Banking;
using ComunitApp.Application.Common;
using ComunitApp.Application.Finance;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
namespace ComunitApp.Api;

[Authorize]
[Route("api/communities/{communityId:guid}")]
public sealed class FinanceController(ExpenseService expenses, ExpenseCorrectionService corrections, BankAccountService accounts, StatementImportService statements, IAntiforgery antiforgery) : BaseController(antiforgery)
{
    [HttpGet("expenses/corrections")]
    public async Task<IResult> Corrections(Guid communityId, CancellationToken ct, [FromQuery] int page = 1) =>
        Respond(await corrections.HistoryAsync(communityId, page, ct));
    [HttpPost("expenses/{expenseId:guid}/corrections")]
    public Task<IResult> Correct(Guid communityId, Guid expenseId, ExpenseCorrectionInput input, CancellationToken ct) =>
        ExecuteWriteAsync(() => corrections.RecordAsync(communityId, expenseId, input, ct));
    [HttpGet("expenses")]
    public async Task<IResult> Expenses(Guid communityId, CancellationToken ct, [FromQuery] int page = 1, [FromQuery] int pageSize = 50, [FromQuery] string? search = null, [FromQuery] string? sortBy = null, [FromQuery] bool descending = true) => Respond(await expenses.ListAsync(communityId, new(page, pageSize, search, sortBy, descending), ct));
    [HttpGet("expenses/{expenseId:guid}")]
    public async Task<IResult> Expense(Guid communityId, Guid expenseId, CancellationToken ct) => Respond(await expenses.GetAsync(communityId, expenseId, ct));
    [HttpPost("expenses")]
    public Task<IResult> CreateExpense(Guid communityId, ExpenseInput input, CancellationToken ct) => ExecuteWriteAsync(() => expenses.CreateAsync(communityId, input, ct));
    [HttpGet("bank-accounts")]
    public async Task<IResult> Accounts(Guid communityId, CancellationToken ct, [FromQuery] int page = 1, [FromQuery] int pageSize = 50, [FromQuery] string? search = null, [FromQuery] string? sortBy = null, [FromQuery] bool descending = false) => Respond(await accounts.ListAsync(communityId, new(page, pageSize, search, sortBy, descending), ct));
    [HttpPost("bank-accounts")]
    public Task<IResult> CreateAccount(Guid communityId, AccountInput input, CancellationToken ct) => ExecuteWriteAsync(() => accounts.CreateAsync(communityId, input, ct));
    [HttpPost("bank-accounts/{accountId:guid}/preferred")]
    public Task<IResult> SetPreferredAccount(Guid communityId, Guid accountId, AccountPreferenceInput input, CancellationToken ct) => ExecuteWriteAsync(() => accounts.SetPreferredAsync(communityId, accountId, input.Preferred, ct));
    [HttpGet("statements")]
    public async Task<IResult> Batches(Guid communityId, CancellationToken ct, [FromQuery] int page = 1, [FromQuery] int pageSize = 50) => Respond(await statements.ListAsync(communityId, new(page, pageSize), ct));
    [HttpGet("statements/{batchId:guid}")]
    public async Task<IResult> Batch(Guid communityId, Guid batchId, CancellationToken ct) => Respond(await statements.GetAsync(communityId, batchId, ct));
    [HttpGet("statements/{batchId:guid}/rows")]
    public async Task<IResult> Rows(Guid communityId, Guid batchId, CancellationToken ct, [FromQuery] int page = 1, [FromQuery] int pageSize = 50) => Respond(await statements.RowsAsync(communityId, batchId, new(page, pageSize), ct));
    [HttpGet("statements/{batchId:guid}/rows/{rowId:guid}")]
    public async Task<IResult> Row(Guid communityId, Guid batchId, Guid rowId, CancellationToken ct) => Respond(await statements.RowAsync(communityId, batchId, rowId, ct));
    [HttpPost("statements/{batchId:guid}/rows/{rowId:guid}/review")]
    public Task<IResult> Review(Guid communityId, Guid batchId, Guid rowId, ReviewInput input, CancellationToken ct) => ExecuteWriteAsync(() => statements.ReviewAsync(communityId, batchId, rowId, input, ct));
    [HttpDelete("statements/{batchId:guid}")]
    public Task<IResult> DeleteBatch(Guid communityId, Guid batchId, CancellationToken ct) => ExecuteWriteAsync(() => statements.DeleteAsync(communityId, batchId, ct));
    [HttpPost("bank-accounts/{accountId:guid}/statements")]
    [RequestSizeLimit(2162688)]
    [RequestFormLimits(MultipartBodyLengthLimit = 2162688, ValueLengthLimit = 8192)]
    public async Task<IResult> Upload(Guid communityId, Guid accountId, [FromForm] IFormFile file, [FromForm] string mapping, [FromForm] string currency, [FromForm] bool currencyConfirmed, CancellationToken ct, [FromForm] string? sheetId = null)
    {
        if (!await IsCsrfValidAsync()) return TypedResults.Problem(statusCode: 400);
        var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
        if (file.Length is < 1 or > 2097152 || extension is not (".csv" or ".xlsx")) return Respond(Outcome<UploadResult>.Invalid("file", "statement.file.invalid"));
        if (currency != "EUR" || !currencyConfirmed) return Respond(Outcome<UploadResult>.Invalid("currency", "currency.unsupported"));
        StatementMapping? options;
        try { options = JsonSerializer.Deserialize<StatementMapping>(mapping, new JsonSerializerOptions(JsonSerializerDefaults.Web)); }
        catch (JsonException) { return Respond(Outcome<UploadResult>.Invalid("mapping", "statement.mapping.invalid")); }
        if (options is null) return Respond(Outcome<UploadResult>.Invalid("mapping", "statement.mapping.invalid"));
        await using var stream = file.OpenReadStream();
        return extension == ".xlsx"
            ? Respond(await statements.UploadWorkbookAsync(communityId, accountId, stream, sheetId ?? "", options, ct))
            : Respond(await statements.UploadAsync(communityId, accountId, stream, options, ct));
    }

    [HttpPost("bank-accounts/{accountId:guid}/statement-layout")]
    [RequestSizeLimit(2162688)]
    [RequestFormLimits(MultipartBodyLengthLimit = 2162688, ValueLengthLimit = 8192)]
    public async Task<IResult> SuggestLayout(Guid communityId, Guid accountId, [FromForm] IFormFile file, CancellationToken ct, [FromForm] string? sheetId = null)
    {
        if (!await IsCsrfValidAsync()) return TypedResults.Problem(statusCode: 400);
        var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
        if (file.Length is < 1 or > 2097152 || extension is not (".csv" or ".xlsx")) return Respond(Outcome<StatementLayoutSuggestion>.Invalid("file", "statement.file.invalid"));
        await using var stream = file.OpenReadStream();
        return Respond(await statements.SuggestLayoutAsync(communityId, accountId, stream, sheetId, extension == ".xlsx", ct));
    }

    [HttpPost("bank-accounts/{accountId:guid}/statement-workbook")]
    [RequestSizeLimit(2162688)]
    [RequestFormLimits(MultipartBodyLengthLimit = 2162688, ValueLengthLimit = 8192)]
    public async Task<IResult> InspectWorkbook(Guid communityId, Guid accountId, [FromForm] IFormFile file, CancellationToken ct)
    {
        if (!await IsCsrfValidAsync()) return TypedResults.Problem(statusCode: 400);
        if (file.Length is < 1 or > 2097152 || !string.Equals(Path.GetExtension(file.FileName), ".xlsx", StringComparison.OrdinalIgnoreCase))
            return Respond(Outcome<StatementWorkbook>.Invalid("file", "statement.file.invalid"));
        await using var stream = file.OpenReadStream();
        return Respond(await statements.InspectWorkbookAsync(communityId, accountId, stream, ct));
    }
}
