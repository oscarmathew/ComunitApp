using ComunitApp.Domain.Expenses;
using ComunitApp.Domain.Communities;
namespace ComunitApp.Domain.Banking;

public sealed class BankAccount
{
    private BankAccount() { }
    public BankAccount(Guid communityId, Guid id, string name, Guid actor, DateTimeOffset at)
    {
        if (communityId == Guid.Empty || id == Guid.Empty || actor == Guid.Empty || !ValidName(name) || at == default || at.Offset != TimeSpan.Zero)
            throw new DomainRuleException("bankAccount.details.invalid");
        CommunityId = communityId; Id = id; Name = name.Trim(); NormalizedName = Name.ToUpperInvariant();
        CreatedByUserId = actor; CreatedAt = at;
    }
    public Guid CommunityId { get; private set; }
    public Guid Id { get; private set; }
    public string Name { get; private set; } = "";
    public string NormalizedName { get; private set; } = "";
    public string Currency { get; private set; } = "EUR";
    public Guid CreatedByUserId { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public bool IsPreferred { get; private set; }
    public static bool ValidName(string? name) => !string.IsNullOrWhiteSpace(name) && name.Trim().Length <= 100;
}
public sealed class StatementBatch
{
    private StatementBatch() { }
    public StatementBatch(Guid communityId, Guid accountId, Guid id, string fileHash, string mappingHash, Guid actor, DateTimeOffset at)
    {
        if (communityId == Guid.Empty || accountId == Guid.Empty || id == Guid.Empty || actor == Guid.Empty || at == default || at.Offset != TimeSpan.Zero ||
            fileHash.Length != 64 || mappingHash.Length != 64 || !fileHash.All(Uri.IsHexDigit) || !mappingHash.All(Uri.IsHexDigit)) throw new DomainRuleException("statement.batch.invalid");
        CommunityId = communityId; AccountId = accountId; Id = id; FileHash = fileHash; MappingHash = mappingHash; CreatedByUserId = actor; CreatedAt = at;
    }
    public Guid CommunityId { get; private set; }
    public Guid AccountId { get; private set; }
    public Guid Id { get; private set; }
    public string FileHash { get; private set; } = "";
    public string MappingHash { get; private set; } = "";
    public Guid CreatedByUserId { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
}
public sealed class StatementImportRow
{
    private StatementImportRow() { }
    public StatementImportRow(Guid communityId, Guid batchId, Guid id, int number, DateOnly? date, DateOnly? valueDate,
        string description, string? signedAmount, string? reference, IEnumerable<string> errors, string? emitter = null)
    {
        if (communityId == Guid.Empty || batchId == Guid.Empty || id == Guid.Empty || number < 1 || description.Length > 4000 || signedAmount?.Length > 32 || reference?.Length > 4000 || emitter?.Length > 200)
            throw new DomainRuleException("statement.row.invalid");
        CommunityId = communityId; BatchId = batchId; Id = id; RowNumber = number; Date = date; ValueDate = valueDate;
        Description = description; SignedAmount = signedAmount; Reference = reference; Emitter = string.IsNullOrWhiteSpace(emitter) ? null : emitter.Trim(); ErrorCodes = string.Join(';', errors);
    }
    public Guid CommunityId { get; private set; }
    public Guid BatchId { get; private set; }
    public Guid Id { get; private set; }
    public int RowNumber { get; private set; }
    public DateOnly? Date { get; private set; }
    public DateOnly? ValueDate { get; private set; }
    public string Description { get; private set; } = "";
    public string? SignedAmount { get; private set; }
    public string? Reference { get; private set; }
    public string? Emitter { get; private set; }
    public string ErrorCodes { get; private set; } = "";
    public string Status { get; private set; } = "Pending";
    public Guid? ExpenseId { get; private set; }
    public long Version { get; private set; } = 1;
    public Guid? ReviewedByUserId { get; private set; }
    public DateTimeOffset? ReviewedAt { get; private set; }
    public string? ReviewNote { get; private set; }
    public decimal? PendingCredit() => Status == "Pending" && ErrorCodes.Length == 0 && Date.HasValue &&
        EuroMoney.TryParse(SignedAmount, out var amount) ? amount : null;
    public bool CanIncorporateExpense => ErrorCodes.Length == 0 && Date.HasValue && EuroMoney.TryParse(SignedAmount, out var signed, true) && signed < 0;
    public bool CanCreateExpense(bool hasPossibleMatches, bool acknowledged) => CanIncorporateExpense && (!hasPossibleMatches || acknowledged);
    public Expense CreateExpense(Guid category, Guid actor, DateTimeOffset at)
    {
        if (!CanIncorporateExpense) throw new DomainRuleException("statement.expense.invalid");
        EuroMoney.TryParse(SignedAmount, out var signed, true);
        return new Expense(CommunityId, Id, category, Date!.Value, Description, EuroMoney.Text(-signed), actor, at, "Statement");
    }
    public void Review(string status, Guid? expenseId, Guid actor, DateTimeOffset at, string? note)
    {
        if (Status != "Pending" || status is not ("Created" or "Linked" or "Ignored") || actor == Guid.Empty || at == default || at.Offset != TimeSpan.Zero ||
            (status != "Ignored" && (!expenseId.HasValue || expenseId == Guid.Empty || !CanIncorporateExpense)) || (status == "Ignored" && expenseId.HasValue) || (status == "Created" && expenseId != Id) || note?.Trim().Length > 1000)
            throw new DomainRuleException("statement.review.invalid");
        Status = status; ExpenseId = expenseId; ReviewedByUserId = actor; ReviewedAt = at; ReviewNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim(); Version++;
    }
}
