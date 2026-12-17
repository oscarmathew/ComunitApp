using ComunitApp.Application.Common;
using ComunitApp.Domain.Banking;
using ComunitApp.Domain.Expenses;
namespace ComunitApp.Application.Finance;

public sealed record AccountDetails(Guid Id, string Name, string Currency, bool IsPreferred = false);
public sealed record AccountInput(Guid RequestId, string Name, string Currency = "EUR");
public sealed record AccountPreferenceInput(bool Preferred);
public sealed record ExpenseStatementLink(Guid Batch, Guid Row, DateOnly? Date, string Account, int RowNumber);
public sealed record ExpenseDetails(Guid Id, Guid CategoryId, string CategoryName, DateOnly Date, string Description, string Amount,
    string Currency, string Origin, DateTimeOffset CreatedAt, string? Remaining = null, IReadOnlyList<ExpensePaymentEntry>? Payments = null,
    bool CanCorrect = false, ExpenseCorrection? Previous = null, ExpenseCorrection? Correction = null,
    IReadOnlyList<ExpenseStatementLink>? StatementLinks = null, IReadOnlyList<ExpenseCorrection>? Classifications = null,
    bool CanClassify = false, Guid? OriginalExpense = null, IReadOnlyList<SupplierCreditEntry>? SupplierCredits = null);
public sealed record ExpenseInput(Guid RequestId, Guid CategoryId, DateOnly Date, string Description, string Amount, string Currency = "EUR");
public sealed record BatchDetails(Guid Id, Guid AccountId, string AccountName, DateTimeOffset CreatedAt, int RowCount, int PendingCount, int InvalidCount, bool CanDelete = false);
public sealed record DeletedBatch(Guid BatchId, int RowCount);
public sealed record UploadResult(Guid BatchId, bool Existing);
public sealed record SimilarStatement(Guid BatchId, Guid RowId, string Status, Guid? ExpenseId);
public sealed record StatementCategorySuggestion(Guid Id, string Name, string Source);
public sealed record RowReview(Guid Id, int RowNumber, DateOnly? Date, DateOnly? ValueDate, string Description, string? Amount, string? Reference,
    string[] Errors, string Status, Guid? ExpenseId, long Version, string? Note, IReadOnlyList<ExpenseDetails> Candidates,
    IReadOnlyList<SimilarStatement> SimilarRows, bool MoreCandidates, bool PossibleMatch, StatementCategorySuggestion? CategorySuggestion = null, string? Emitter = null, bool CanMatchReceipts = false);
public sealed record ReviewInput(long Version, string Action, Guid? CategoryId, Guid? ExpenseId, bool AcknowledgePossibleDuplicate, string? Note, bool RememberCategory = false);
public enum FinancialWriteStatus { Written, Existing, NotFound, Conflict, DuplicateName }
public sealed record FinancialWrite<T>(FinancialWriteStatus Status, T? Value = default);
public interface IBankAccountRepository
{
    Task<IReadOnlyList<AccountDetails>> ListAsync(Guid community, Guid user, PageQuery page, CancellationToken ct);
    Task<AccountDetails?> GetAsync(Guid community, Guid account, Guid user, CancellationToken ct);
    Task<FinancialWrite<AccountDetails>> CreateAsync(BankAccount account, CancellationToken ct);
    Task<FinancialWrite<AccountDetails>> SetPreferredAsync(Guid community, Guid account, Guid user, bool preferred, CancellationToken ct);
}
public interface IExpenseRepository
{
    Task<IReadOnlyList<ExpenseDetails>> ListAsync(Guid community, Guid user, PageQuery page, CancellationToken ct);
    Task<ExpenseDetails?> GetAsync(Guid community, Guid expense, Guid user, CancellationToken ct);
    Task<FinancialWrite<ExpenseDetails>> CreateAsync(Expense expense, CancellationToken ct);
}
public interface IStatementRepository
{
    Task<IReadOnlyList<BatchDetails>> ListAsync(Guid community, Guid user, PageQuery page, CancellationToken ct);
    Task<BatchDetails?> GetAsync(Guid community, Guid batch, Guid user, CancellationToken ct);
    Task<FinancialWrite<UploadResult>> StoreAsync(StatementBatch batch, IReadOnlyList<StatementImportRow> rows, CancellationToken ct);
    Task<IReadOnlyList<RowReview>> RowsAsync(Guid community, Guid batch, Guid user, PageQuery page, CancellationToken ct);
    Task<RowReview?> RowAsync(Guid community, Guid batch, Guid row, Guid user, CancellationToken ct);
    Task<FinancialWrite<RowReview>> ReviewAsync(Guid community, Guid batch, Guid row, Guid user, ReviewInput input, DateTimeOffset at, CancellationToken ct);
    Task<FinancialWrite<DeletedBatch>> DeleteAsync(Guid community, Guid batch, Guid user, DateTimeOffset at, CancellationToken ct);
}
