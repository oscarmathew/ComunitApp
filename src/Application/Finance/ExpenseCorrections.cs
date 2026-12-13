using ComunitApp.Application.Communities;
using ComunitApp.Application.Common;
using ComunitApp.Application.Identity;
using ComunitApp.Domain.Expenses;

namespace ComunitApp.Application.Finance;

public sealed record ExpenseCorrectionInput(Guid RequestId, string Action, string Reason, ExpenseInput? Replacement = null);
public sealed record ExpenseCorrection(Guid Original, string Description, string Amount, Guid? Replacement,
    string Reason, Guid Actor, DateTimeOffset RecordedAt);

public interface IExpenseCorrectionRepository
{
    Task<IReadOnlyList<ExpenseCorrection>> HistoryAsync(Guid community, Guid actor, PageQuery page, CancellationToken ct);
    Task<Outcome<Guid>> RecordAsync(Guid community, Guid original, Guid actor, Guid requestId,
        string reason, Expense? replacement, CancellationToken ct);
}

public sealed class ExpenseCorrectionService(IExpenseCorrectionRepository repository, ICommunityAccessPolicy access,
    ICurrentAccount current, TimeProvider time) : BaseLogic(current)
{
    public async Task<Outcome<PageWindow<ExpenseCorrection>>> HistoryAsync(Guid community, int page, CancellationToken ct)
    {
        if (CurrentUserId is not Guid actor || !await access.CanAdministerAsync(community, ct))
            return Outcome<PageWindow<ExpenseCorrection>>.Fail(Failure.NotFound);
        var query = new PageQuery(page, 20, IncludeNext: true);
        var invalid = Validation.Check<PageWindow<ExpenseCorrection>, PageQuery>(new PageQueryValidator(), query);
        if (invalid is not null) return invalid;
        var rows = await repository.HistoryAsync(community, actor, query, ct);
        return Outcome<PageWindow<ExpenseCorrection>>.Success(PageWindow<ExpenseCorrection>.From(rows, page, query.PageSize));
    }

    public async Task<Outcome<Guid>> RecordAsync(Guid community, Guid original, ExpenseCorrectionInput input, CancellationToken ct)
    {
        if (CurrentUserId is not Guid actor || !await access.CanAdministerAsync(community, ct))
            return Outcome<Guid>.Fail(Failure.NotFound);
        if (input.RequestId == Guid.Empty || original == Guid.Empty || input.Action is not ("Replace" or "Cancel") ||
            (input.Action == "Replace") != (input.Replacement is not null))
            return Outcome<Guid>.Invalid("action", "expense.correction.invalid");
        if (!Expense.ValidDescription(input.Reason))
            return Outcome<Guid>.Invalid("reason", "expense.reason.invalid");

        Expense? replacement = null;
        if (input.Replacement is { } data)
        {
            var invalid = Validation.Check<Guid, ExpenseInput>(new ExpenseInputValidator(), data);
            if (invalid is not null) return invalid;
            if (data.RequestId != input.RequestId || data.RequestId == original)
                return Outcome<Guid>.Invalid("requestId", "request.id.invalid");
            replacement = new Expense(community, input.RequestId, data.CategoryId, data.Date, data.Description,
                data.Amount, actor, time.GetUtcNow(), "Manual");
        }
        return await repository.RecordAsync(community, original, actor, input.RequestId, input.Reason.Trim(), replacement, ct);
    }
}
