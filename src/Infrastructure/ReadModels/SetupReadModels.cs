namespace ComunitApp.Infrastructure.ReadModels;

// Read-only projections of tables owned by raw SQL migrations; excluded from EF migrations.
public sealed class BudgetEntryRecord
{
    public Guid Community { get; private set; }
    public DateOnly StartDate { get; private set; }
    public DateOnly EndDate { get; private set; }
    public bool Approved { get; private set; }
}

public sealed class DuesSettingRecord
{
    public Guid Community { get; private set; }
    public DateOnly StartDate { get; private set; }
}

public sealed class TreasuryClosingRecord
{
    public Guid Community { get; private set; }
    public Guid Account { get; private set; }
    public int Revision { get; private set; }
    public DateOnly ClosingDate { get; private set; }
    public decimal Amount { get; private set; }
}

// Allocation totals per statement row from the credit_totals and debit_totals views.
public sealed class CreditTotalRecord
{
    public Guid Community { get; private set; }
    public Guid Row { get; private set; }
    public bool? Complete { get; private set; }
}

public sealed class DebitTotalRecord
{
    public Guid Community { get; private set; }
    public Guid Row { get; private set; }
    public bool? Complete { get; private set; }
}

public sealed class CurrentReturnRecord
{
    public Guid Community { get; private set; }
    public Guid Debit { get; private set; }
}
