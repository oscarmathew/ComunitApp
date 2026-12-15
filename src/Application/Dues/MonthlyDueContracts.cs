using ComunitApp.Application.Allocation;
using ComunitApp.Application.Budgets;
using ComunitApp.Application.Common;
using ComunitApp.Domain.Assessments;
using ComunitApp.Domain.Dues;

namespace ComunitApp.Application.Dues;

public sealed record DraftDueInput(DateOnly Start, string? ReserveRate, IReadOnlyList<BudgetLineInput> Lines,
    IReadOnlyList<CategoryRule> Rules);
public sealed record DueProjection(DueAmounts Totals, IReadOnlyList<PropertyDue> Properties,
    IReadOnlyList<AllocationPreviewExclusion> Excluded);
public sealed record DraftDueImpact(DateOnly PeriodStart, DueProjection Projection, DateOnly? PreviousDate,
    IReadOnlyDictionary<Guid, string> PreviousTotals);

public sealed record DueMonthInput(DateOnly BudgetStart, int BudgetVersion, DateOnly DueDate);
public sealed record DuePayerChoice(Guid PropertyId, Guid OwnershipId);
public sealed record ConfirmDueMonth(DueMonthInput Month, string ReviewToken, IReadOnlyList<DuePayerChoice> Payers);
public sealed record DuePropertyReview(PropertyDue Due, IReadOnlyList<OwnershipPeriod> Payers);
public sealed record DueMonthReview(DuesPreview Preview, IReadOnlyList<DuePropertyReview> Properties, string ReviewToken);
public sealed record DueMonthEntry(Guid Id, DateOnly BudgetStart, int BudgetVersion, int Period, DateOnly DueDate,
    int SettingsRevision, string CollectionName, string? ReserveName, DateTimeOffset RecordedAt);
public sealed record DuePropertyEntry(Guid PropertyId, string PropertyName, decimal Ordinary, decimal Reserve,
    Guid? OwnershipId, string? PayerName, Guid? ReceiptId = null, DateTimeOffset? IssuedAt = null, string? Remaining = null, bool Cancelled = false);
public sealed record ConsolidatedDueMonth(DueMonthEntry Entry, IReadOnlyList<DuePropertyEntry> Properties);
public sealed record ExistingDueMonth(Guid Id, string RequestHash);

public interface IMonthlyDuesRepository
{
    Task<Outcome<T>> WithinSnapshotAsync<T>(Guid community, Guid actor, bool writing,
        Func<Task<Outcome<T>>> operation, CancellationToken ct);
    Task<List<DueMonthEntry>> ListAsync(Guid community, Guid actor, CancellationToken ct);
    Task<ConsolidatedDueMonth?> ReadAsync(Guid community, Guid id, Guid actor, CancellationToken ct);
    Task<int> IssueReceiptsAsync(Guid community, Guid id, Guid actor, CancellationToken ct);
    Task<ExistingDueMonth?> FindAsync(Guid community, DateOnly start, int period, DateOnly due, Guid actor, CancellationToken ct);
    Task<List<DuePeriodAmounts>> AmountsAsync(Guid community, DateOnly start, Guid actor, CancellationToken ct);
    Task<bool> InsertAsync(Guid community, DueMonthEntry entry, string requestHash,
        IReadOnlyList<DuePropertyEntry> properties, Guid actor, CancellationToken ct);
}

public sealed record OrdinaryReceipt(Guid Id, DateTimeOffset IssuedAt, string? Remaining = null, bool Cancelled = false);
public sealed record DuePropertyDetail(PropertyDue Due, string? PayerName, OrdinaryReceipt? Receipt);
public sealed record DueMonthDetails(DueMonthEntry Entry, IReadOnlyList<DuePropertyDetail> Properties);
