using ComunitApp.Application.Common;
using ComunitApp.Application.Communities;
using ComunitApp.Application.Identity;
using FluentValidation;

namespace ComunitApp.Application.Finance;

public sealed record ExpenseReportQuery(DateOnly? From = null, DateOnly? To = null, string? Search = null,
    int Page = 1, int PageSize = 50, string? SortBy = null, bool Descending = true, Guid? CategoryId = null)
{
    public PageQuery Paging => new(Page, PageSize, Search, SortBy, Descending, true);
}
public sealed record ExpenseCategoryTotal(Guid Id, string Name, long Count, string Total);
public sealed record ExpenseReport(long Count, string Total, string Currency, PageWindow<ExpenseDetails> Rows,
    string CommunityName, IReadOnlyList<ExpenseCategoryTotal> Categories, string PriorAdjustments = "0.00", long PriorCount = 0);
public sealed record ExpenseExport(byte[] Content, string ContentType, string FileName);
public interface IExpenseReportReader
{
    Task<ExpenseReport?> ReadAsync(Guid community, Guid user, ExpenseReportQuery query, CancellationToken ct);
    Task<IReadOnlyList<ExpenseDetails>?> ReadExportAsync(Guid community, Guid user, ExpenseReportQuery query, int maximumRows, CancellationToken ct);
}
public interface IExpenseCsvWriter
{
    byte[] Write(IReadOnlyList<ExpenseDetails> rows);
}
public sealed class ExpenseReportQueryValidator : AbstractValidator<ExpenseReportQuery>
{
    public ExpenseReportQueryValidator()
    {
        RuleFor(x => x.Paging).SetValidator(new PageQueryValidator("date", "description", "amount"));
        RuleFor(x => x.From).Must(date => date is null || date != default(DateOnly)).WithErrorCode("report.date.invalid");
        RuleFor(x => x.To).Must(date => date is null || date != default(DateOnly)).WithErrorCode("report.date.invalid");
        RuleFor(x => x).Must(x => !x.From.HasValue || !x.To.HasValue || x.From.Value <= x.To.Value).WithErrorCode("report.period.invalid");
    }
}
public sealed class ExpenseReportService(IExpenseReportReader reader, IExpenseCsvWriter csv, ICommunityAccessPolicy access,
    ICurrentAccount current) : BaseLogic(current)
{
    public const int MaximumExportRows = 5000;
    public async Task<Outcome<ExpenseReport>> ReadAsync(Guid community, ExpenseReportQuery query, CancellationToken ct)
    {
        if (!CurrentUserId.HasValue || !await access.CanAdministerAsync(community, ct)) return Outcome<ExpenseReport>.Fail(Failure.NotFound);
        var invalid = Validation.Check<ExpenseReport, ExpenseReportQuery>(new ExpenseReportQueryValidator(), query);
        if (invalid is not null) return invalid;
        var result = await reader.ReadAsync(community, CurrentUserId.Value, query, ct);
        return result is null ? Outcome<ExpenseReport>.Fail(Failure.NotFound) : Outcome<ExpenseReport>.Success(result);
    }
    public async Task<Outcome<ExpenseExport>> ExportAsync(Guid community, ExpenseReportQuery query, CancellationToken ct)
    {
        if (!CurrentUserId.HasValue || !await access.CanAdministerAsync(community, ct)) return Outcome<ExpenseExport>.Fail(Failure.NotFound);
        var invalid = Validation.Check<ExpenseExport, ExpenseReportQuery>(new ExpenseReportQueryValidator(), query);
        if (invalid is not null) return invalid;
        var rows = await reader.ReadExportAsync(community, CurrentUserId.Value, query, MaximumExportRows, ct);
        if (rows is null) return Outcome<ExpenseExport>.Fail(Failure.NotFound);
        if (rows.Count > MaximumExportRows) return Outcome<ExpenseExport>.Invalid("period", "report.export.tooMany");
        return Outcome<ExpenseExport>.Success(new(csv.Write(rows), "text/csv; charset=utf-8", "comunitapp-despeses.csv"));
    }
}
