using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ComunitApp.Application.Banking;
using ComunitApp.Application.Common;
using ComunitApp.Application.Communities;
using ComunitApp.Application.Identity;
using ComunitApp.Domain.Banking;
using ComunitApp.Domain.Expenses;
namespace ComunitApp.Application.Finance;

public sealed class BankAccountService(IBankAccountRepository repository, ICommunityAccessPolicy access, ICurrentAccount current, TimeProvider time) : BaseLogic(current)
{
    public async Task<Outcome<PageWindow<AccountDetails>>> ListAsync(Guid community, PageQuery page, CancellationToken ct)
    {
        if (!CurrentUserId.HasValue || !await access.CanAdministerAsync(community, ct)) return Outcome<PageWindow<AccountDetails>>.Fail(Failure.NotFound);
        var invalid = Validation.Check<PageWindow<AccountDetails>, PageQuery>(new PageQueryValidator("name"), page);
        if (invalid is not null) return invalid;
        return Outcome<PageWindow<AccountDetails>>.Success(PageWindow<AccountDetails>.From(await repository.ListAsync(community, CurrentUserId.Value, page with { IncludeNext = true }, ct), page.Page, page.PageSize));
    }
    public async Task<Outcome<AccountDetails>> CreateAsync(Guid community, AccountInput input, CancellationToken ct)
    {
        if (!CurrentUserId.HasValue || !await access.CanAdministerAsync(community, ct)) return Outcome<AccountDetails>.Fail(Failure.NotFound);
        var invalid = Validation.Check<AccountDetails, AccountInput>(new AccountInputValidator(), input);
        if (invalid is not null) return invalid;
        var result = await repository.CreateAsync(new BankAccount(community, input.RequestId, input.Name, CurrentUserId.Value, time.GetUtcNow()), ct);
        return result.Status switch
        {
            FinancialWriteStatus.Written or FinancialWriteStatus.Existing => Outcome<AccountDetails>.Success(result.Value!),
            FinancialWriteStatus.DuplicateName => Outcome<AccountDetails>.Invalid("name", "bankAccount.name.duplicate"),
            FinancialWriteStatus.Conflict => Outcome<AccountDetails>.Fail(Failure.Conflict),
            _ => Outcome<AccountDetails>.Fail(Failure.NotFound),
        };
    }
    // At most one preferred account per community; marking another one replaces it.
    public async Task<Outcome<AccountDetails>> SetPreferredAsync(Guid community, Guid account, bool preferred, CancellationToken ct)
    {
        if (!CurrentUserId.HasValue || !await access.CanAdministerAsync(community, ct)) return Outcome<AccountDetails>.Fail(Failure.NotFound);
        var result = await repository.SetPreferredAsync(community, account, CurrentUserId.Value, preferred, ct);
        return result.Status == FinancialWriteStatus.Written ? Outcome<AccountDetails>.Success(result.Value!) : Outcome<AccountDetails>.Fail(Failure.NotFound);
    }
}
public sealed class ExpenseService(IExpenseRepository repository, ICommunityAccessPolicy access, ICurrentAccount current, TimeProvider time) : BaseLogic(current)
{
    public async Task<Outcome<PageWindow<ExpenseDetails>>> ListAsync(Guid community, PageQuery page, CancellationToken ct)
    {
        if (!CurrentUserId.HasValue || !await access.CanAdministerAsync(community, ct)) return Outcome<PageWindow<ExpenseDetails>>.Fail(Failure.NotFound);
        var invalid = Validation.Check<PageWindow<ExpenseDetails>, PageQuery>(new PageQueryValidator("date", "description", "amount"), page);
        if (invalid is not null) return invalid;
        return Outcome<PageWindow<ExpenseDetails>>.Success(PageWindow<ExpenseDetails>.From(await repository.ListAsync(community, CurrentUserId.Value, page with { IncludeNext = true }, ct), page.Page, page.PageSize));
    }
    public async Task<Outcome<ExpenseDetails>> GetAsync(Guid community, Guid expense, CancellationToken ct)
    {
        if (!CurrentUserId.HasValue) return Outcome<ExpenseDetails>.Fail(Failure.Unauthorized);
        var result = await repository.GetAsync(community, expense, CurrentUserId.Value, ct);
        return result is null ? Outcome<ExpenseDetails>.Fail(Failure.NotFound) : Outcome<ExpenseDetails>.Success(result);
    }
    public async Task<Outcome<ExpenseDetails>> CreateAsync(Guid community, ExpenseInput input, CancellationToken ct)
    {
        if (!CurrentUserId.HasValue || !await access.CanAdministerAsync(community, ct)) return Outcome<ExpenseDetails>.Fail(Failure.NotFound);
        var invalid = Validation.Check<ExpenseDetails, ExpenseInput>(new ExpenseInputValidator(), input);
        if (invalid is not null) return invalid;
        var result = await repository.CreateAsync(new Expense(community, input.RequestId, input.CategoryId, input.Date, input.Description, input.Amount, CurrentUserId.Value, time.GetUtcNow(), "Manual"), ct);
        return result.Status switch
        {
            FinancialWriteStatus.Written or FinancialWriteStatus.Existing => Outcome<ExpenseDetails>.Success(result.Value!),
            FinancialWriteStatus.Conflict => Outcome<ExpenseDetails>.Fail(Failure.Conflict),
            _ => Outcome<ExpenseDetails>.Fail(Failure.NotFound),
        };
    }
}
public sealed class StatementImportService(IStatementRepository repository, IBankAccountRepository accounts, IBankStatementParser parser,
    ICommunityAccessPolicy access, ICurrentAccount current, TimeProvider time, IWorkbookStatementParser workbookParser) : BaseLogic(current)
{
    public async Task<Outcome<PageWindow<BatchDetails>>> ListAsync(Guid community, PageQuery page, CancellationToken ct)
    {
        if (!CurrentUserId.HasValue || !await access.CanAdministerAsync(community, ct)) return Outcome<PageWindow<BatchDetails>>.Fail(Failure.NotFound);
        var invalid = Validation.Check<PageWindow<BatchDetails>, PageQuery>(new PageQueryValidator(), page);
        if (invalid is not null) return invalid;
        return Outcome<PageWindow<BatchDetails>>.Success(PageWindow<BatchDetails>.From(await repository.ListAsync(community, CurrentUserId.Value, page with { IncludeNext = true }, ct), page.Page, page.PageSize));
    }
    public async Task<Outcome<BatchDetails>> GetAsync(Guid community, Guid batch, CancellationToken ct)
    {
        if (!CurrentUserId.HasValue) return Outcome<BatchDetails>.Fail(Failure.Unauthorized);
        var result = await repository.GetAsync(community, batch, CurrentUserId.Value, ct);
        return result is null ? Outcome<BatchDetails>.Fail(Failure.NotFound) : Outcome<BatchDetails>.Success(result);
    }
    public async Task<Outcome<UploadResult>> UploadAsync(Guid community, Guid account, Stream file, StatementMapping mapping, CancellationToken ct)
    {
        if (!CurrentUserId.HasValue || await accounts.GetAsync(community, account, CurrentUserId.Value, ct) is null) return Outcome<UploadResult>.Fail(Failure.NotFound);
        StatementPreview parsed;
        try { parsed = await parser.ParseAsync(file, mapping, 2, ct); }
        catch (StatementParseException error) { return Outcome<UploadResult>.Invalid("file", error.Code); }
        return await StorePreparedAsync(community, account, parsed, mapping, "csv-v1|EUR|2|", ct);
    }
    public async Task<Outcome<StatementWorkbook>> InspectWorkbookAsync(Guid community, Guid account, Stream file, CancellationToken ct)
    {
        if (!CurrentUserId.HasValue || await accounts.GetAsync(community, account, CurrentUserId.Value, ct) is null) return Outcome<StatementWorkbook>.Fail(Failure.NotFound);
        try { return Outcome<StatementWorkbook>.Success(await workbookParser.InspectAsync(file, ct)); }
        catch (StatementParseException error) { return Outcome<StatementWorkbook>.Invalid("file", error.Code); }
    }
    public async Task<Outcome<UploadResult>> UploadWorkbookAsync(Guid community, Guid account, Stream file, string sheetId, StatementMapping mapping, CancellationToken ct)
    {
        if (!CurrentUserId.HasValue || await accounts.GetAsync(community, account, CurrentUserId.Value, ct) is null) return Outcome<UploadResult>.Fail(Failure.NotFound);
        StatementPreview parsed;
        try { parsed = await workbookParser.ParseAsync(file, sheetId, mapping, 2, ct); }
        catch (StatementParseException error) { return Outcome<UploadResult>.Invalid("file", error.Code); }
        return await StorePreparedAsync(community, account, parsed, mapping with { Delimiter = ';' }, "xlsx-v1|EUR|2|" + JsonSerializer.Serialize(sheetId) + "|", ct);
    }
    public async Task<Outcome<StatementLayoutSuggestion>> SuggestLayoutAsync(Guid community, Guid account, Stream file, string? sheetId, bool workbook, CancellationToken ct)
    {
        if (!CurrentUserId.HasValue || await accounts.GetAsync(community, account, CurrentUserId.Value, ct) is null) return Outcome<StatementLayoutSuggestion>.Fail(Failure.NotFound);
        try
        {
            var sample = workbook ? await workbookParser.SampleAsync(file, sheetId ?? "", ct) : await parser.SampleAsync(file, ct);
            return Outcome<StatementLayoutSuggestion>.Success(StatementLayoutSuggester.Suggest(sample));
        }
        catch (StatementParseException error) { return Outcome<StatementLayoutSuggestion>.Invalid("file", error.Code); }
    }
    private async Task<Outcome<UploadResult>> StorePreparedAsync(Guid community, Guid account, StatementPreview parsed,
        StatementMapping mapping, string prefix, CancellationToken ct)
    {
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(prefix + JsonSerializer.Serialize(mapping))));
        var batch = new StatementBatch(community, account, Guid.NewGuid(), parsed.ContentHash, hash, CurrentUserId!.Value, time.GetUtcNow());
        var rows = parsed.Rows.Select(row =>
        {
            var errors = row.Errors.ToList();
            if (row.Amount is not null && !EuroMoney.TryParse(row.Amount, out _, true)) errors.Add("statement.amount.invalid");
            if (mapping.CurrencyColumn.HasValue && !string.Equals(row.Currency, "EUR", StringComparison.OrdinalIgnoreCase)) errors.Add("statement.currency.invalid");
            return new StatementImportRow(community, batch.Id, Guid.NewGuid(), row.RowNumber, row.Date, row.ValueDate,
                row.Description, row.Amount, row.Reference, errors.Distinct(), row.Emitter);
        }).ToArray();
        var result = await repository.StoreAsync(batch, rows, ct);
        return result.Status is FinancialWriteStatus.Written or FinancialWriteStatus.Existing ? Outcome<UploadResult>.Success(result.Value!) : Outcome<UploadResult>.Fail(Failure.NotFound);
    }
    public async Task<Outcome<PageWindow<RowReview>>> RowsAsync(Guid community, Guid batch, PageQuery page, CancellationToken ct)
    {
        if (!CurrentUserId.HasValue || await repository.GetAsync(community, batch, CurrentUserId.Value, ct) is null) return Outcome<PageWindow<RowReview>>.Fail(Failure.NotFound);
        var invalid = Validation.Check<PageWindow<RowReview>, PageQuery>(new PageQueryValidator(), page);
        if (invalid is not null) return invalid;
        return Outcome<PageWindow<RowReview>>.Success(PageWindow<RowReview>.From(await repository.RowsAsync(community, batch, CurrentUserId.Value, page with { IncludeNext = true }, ct), page.Page, page.PageSize));
    }
    public async Task<Outcome<RowReview>> RowAsync(Guid community, Guid batch, Guid row, CancellationToken ct)
    {
        if (!CurrentUserId.HasValue) return Outcome<RowReview>.Fail(Failure.Unauthorized);
        var result = await repository.RowAsync(community, batch, row, CurrentUserId.Value, ct);
        return result is null ? Outcome<RowReview>.Fail(Failure.NotFound) : Outcome<RowReview>.Success(result);
    }
    public async Task<Outcome<RowReview>> ReviewAsync(Guid community, Guid batch, Guid row, ReviewInput input, CancellationToken ct)
    {
        if (!CurrentUserId.HasValue || !await access.CanAdministerAsync(community, ct)) return Outcome<RowReview>.Fail(Failure.NotFound);
        var invalid = Validation.Check<RowReview, ReviewInput>(new ReviewInputValidator(), input);
        if (invalid is not null) return invalid;
        var result = await repository.ReviewAsync(community, batch, row, CurrentUserId.Value, input, time.GetUtcNow(), ct);
        return result.Status switch
        {
            FinancialWriteStatus.Written or FinancialWriteStatus.Existing => Outcome<RowReview>.Success(result.Value!),
            FinancialWriteStatus.Conflict => Outcome<RowReview>.Fail(Failure.Conflict),
            _ => Outcome<RowReview>.Fail(Failure.NotFound),
        };
    }
    public async Task<Outcome<DeletedBatch>> DeleteAsync(Guid community, Guid batch, CancellationToken ct)
    {
        if (!CurrentUserId.HasValue || !await access.CanAdministerAsync(community, ct)) return Outcome<DeletedBatch>.Fail(Failure.NotFound);
        var result = await repository.DeleteAsync(community, batch, CurrentUserId.Value, time.GetUtcNow(), ct);
        return result.Status switch
        {
            FinancialWriteStatus.Written => Outcome<DeletedBatch>.Success(result.Value!),
            FinancialWriteStatus.Conflict => Outcome<DeletedBatch>.Fail(Failure.Conflict),
            _ => Outcome<DeletedBatch>.Fail(Failure.NotFound),
        };
    }
}
