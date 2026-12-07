using ComunitApp.Domain.Communities;
namespace ComunitApp.Domain.Expenses;

public sealed class ExpenseCategory
{
    private ExpenseCategory() { }
    public ExpenseCategory(Guid communityId, Guid id, string name, string? description)
    {
        if (communityId == Guid.Empty || id == Guid.Empty) throw new DomainRuleException("expenseCategory.id.invalid");
        CommunityId = communityId; Id = id; ChangeDetails(name, description);
    }
    public Guid CommunityId { get; private set; }
    public Guid Id { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public string NormalizedName { get; private set; } = string.Empty;
    public string? Description { get; private set; }
    public long Version { get; private set; } = 1;
    public static bool ValidName(string? value) => !string.IsNullOrWhiteSpace(value) && value.Trim().Length <= 100;
    public static bool ValidDescription(string? value) => value is null || value.Trim().Length <= 1000;
    public static string NormalizeName(string value) => value.Trim().ToUpperInvariant();
    public static string? NormalizeDescription(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    public void ChangeDetails(string name, string? description)
    {
        if (!ValidName(name)) throw new DomainRuleException("expenseCategory.name.invalid");
        if (!ValidDescription(description)) throw new DomainRuleException("expenseCategory.description.invalid");
        Name = name.Trim(); NormalizedName = NormalizeName(name); Description = NormalizeDescription(description);
    }
}

public sealed class ExpenseCategoryRevision
{
    private ExpenseCategoryRevision() { }
    public ExpenseCategoryRevision(Guid communityId, Guid categoryId, Guid id, long version, string name, string? description,
        string reason, Guid changedByUserId, DateTimeOffset changedAt)
    {
        if (communityId == Guid.Empty || categoryId == Guid.Empty || id == Guid.Empty || changedByUserId == Guid.Empty)
            throw new DomainRuleException("expenseCategory.id.invalid");
        if (version < 1) throw new DomainRuleException("version.invalid");
        if (!ExpenseCategory.ValidName(name) || !ExpenseCategory.ValidDescription(description)) throw new DomainRuleException("expenseCategory.details.invalid");
        if (!ValidReason(reason)) throw new DomainRuleException("expenseCategory.reason.invalid");
        if (changedAt == default || changedAt.Offset != TimeSpan.Zero) throw new DomainRuleException("expenseCategory.changedAt.invalid");
        CommunityId = communityId; CategoryId = categoryId; Id = id; Version = version; Name = name.Trim();
        Description = ExpenseCategory.NormalizeDescription(description); Reason = reason.Trim(); ChangedByUserId = changedByUserId; ChangedAt = changedAt;
    }
    public Guid CommunityId { get; private set; }
    public Guid CategoryId { get; private set; }
    public Guid Id { get; private set; }
    public long Version { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public string? Description { get; private set; }
    public string Reason { get; private set; } = string.Empty;
    public Guid ChangedByUserId { get; private set; }
    public DateTimeOffset ChangedAt { get; private set; }
    public static bool ValidReason(string? reason) => !string.IsNullOrWhiteSpace(reason) && reason.Trim().Length <= 1000;
}
