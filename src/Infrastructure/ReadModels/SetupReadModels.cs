namespace ComunitApp.Infrastructure.ReadModels;

// Read-only projections of tables owned by raw SQL migrations; excluded from EF migrations.
public sealed class BudgetEntryRecord
{
    public Guid Community { get; private set; }
    public DateOnly StartDate { get; private set; }
    public bool Approved { get; private set; }
}

public sealed class DuesSettingRecord
{
    public Guid Community { get; private set; }
    public DateOnly StartDate { get; private set; }
}
