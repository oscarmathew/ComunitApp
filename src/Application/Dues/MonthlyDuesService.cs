using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using ComunitApp.Application.Assessments;
using ComunitApp.Application.Common;
using ComunitApp.Application.Identity;
using ComunitApp.Domain.Budgets;
using ComunitApp.Domain.Dues;
using ComunitApp.Domain.Expenses;

namespace ComunitApp.Application.Dues;

public sealed class MonthlyDuesService(ICurrentAccount account, IMonthlyDuesRepository repository,
    IDuesSettingsRepository settings, DuesPreviewService calculator, IReceiptRepository receipts, TimeProvider clock)
    : BaseLogic(account)
{
    public Task<Outcome<List<DueMonthEntry>>> ListAsync(Guid community, CancellationToken ct) =>
        WithinSnapshotAsync(community, false, async actor =>
            Outcome<List<DueMonthEntry>>.Success(await repository.ListAsync(community, actor, ct)), ct);

    public Task<Outcome<DueMonthDetails>> ReadAsync(Guid community, Guid id, CancellationToken ct) =>
        WithinSnapshotAsync(community, false, async actor => await repository.ReadAsync(community, id, actor, ct) is { } result
            ? Outcome<DueMonthDetails>.Success(Details(result))
            : Outcome<DueMonthDetails>.Fail(Failure.NotFound), ct);

    public Task<Outcome<DueMonthDetails>> IssueReceiptsAsync(Guid community, Guid id, CancellationToken ct) =>
        WithinSnapshotAsync(community, true, async actor =>
        {
            var month = await repository.ReadAsync(community, id, actor, ct);
            if (month is null) return Outcome<DueMonthDetails>.Fail(Failure.NotFound);
            var payable = month.Properties.Where(row => row.Ordinary + row.Reserve > 0).ToList();
            if (payable.Count == 0) return Outcome<DueMonthDetails>.Invalid("month", "dues.month.zero");
            var pending = payable.Count(row => row.ReceiptId is null);
            if (pending == 0) return Outcome<DueMonthDetails>.Success(Details(month));

            if (await repository.IssueReceiptsAsync(community, id, actor, ct) != pending)
                return Outcome<DueMonthDetails>.Fail(Failure.Conflict);
            var issued = await repository.ReadAsync(community, id, actor, ct);
            return issued is null ? Outcome<DueMonthDetails>.Fail(Failure.NotFound)
                : Outcome<DueMonthDetails>.Success(Details(issued));
        }, ct);

    private static DueMonthDetails Details(ConsolidatedDueMonth month) => new(month.Entry, month.Properties.Select(row =>
        new DuePropertyDetail(new(row.PropertyId, row.PropertyName, DuesPreviewService.Amounts(
            new(row.PropertyId, row.PropertyName, row.Ordinary, row.Reserve))), row.PayerName,
            row is { ReceiptId: Guid id, IssuedAt: DateTimeOffset issuedAt } ? new(id, issuedAt, row.Remaining, row.Cancelled) : null)).ToList());

    public Task<Outcome<DraftDueImpact>> DraftImpactAsync(Guid community, DraftDueInput input, CancellationToken ct) =>
        WithinSnapshotAsync(community, false, async actor =>
        {
            var start = input.Start;
            if (start == default || start.Year >= 9999 || !BudgetTerms.ValidReserve(input.ReserveRate) ||
                input.Lines is not { Count: > 0 } ||
                input.Lines.Any(line => line is null || line.Id == Guid.Empty || !EuroMoney.TryParse(line.Amount, out _)) ||
                input.Lines.Select(line => line.Id).Distinct().Count() != input.Lines.Count)
                return Outcome<DraftDueImpact>.Invalid("draft", "budget.draft.invalid");

            var months = await repository.ListAsync(community, actor, ct);
            var pending = Enumerable.Range(0, 12).FirstOrDefault(index =>
                !months.Any(row => row.BudgetStart == start && row.Period == index), -1);
            if (pending < 0) return Outcome<DraftDueImpact>.Invalid("start", "dues.month.consolidated");

            var history = await repository.AmountsAsync(community, start, actor, ct);
            var periodStart = start.AddMonths(pending);
            var result = await calculator.ProjectAsync(community, start, pending, periodStart,
                input.ReserveRate, input.Lines, input.Rules, history, ct);
            if (result.Value is not { } projection) return new Outcome<DraftDueImpact>(default, result.Error, result.ValidationErrors);

            var previous = months.Where(row => row.DueDate < periodStart).MaxBy(row => row.DueDate);
            var totals = new Dictionary<Guid, string>();
            if (previous is not null)
            {
                var amounts = previous.BudgetStart == start ? history :
                    await repository.AmountsAsync(community, previous.BudgetStart, actor, ct);
                totals = amounts.Where(row => row.Period == previous.Period)
                    .ToDictionary(row => row.PropertyId, row => EuroMoney.Text(row.Ordinary + row.Reserve));
            }
            return Outcome<DraftDueImpact>.Success(new(periodStart, projection, previous?.DueDate, totals));
        }, ct);

    public Task<Outcome<DuesPreview>> PreviewAsync(Guid community, DuesPreviewInput input, CancellationToken ct) =>
        WithinSnapshotAsync(community, false, async actor =>
        {
            var history = await repository.AmountsAsync(community, input.BudgetStart, actor, ct);
            return await calculator.PreviewAsync(community, input, history, ct);
        }, ct);

    public Task<Outcome<DueMonthReview>> ReviewAsync(Guid community, DueMonthInput input, CancellationToken ct) =>
        WithinSnapshotAsync(community, false, async actor =>
        {
            if (!TryPeriod(input, out var period)) return Outcome<DueMonthReview>.Fail(Failure.Invalid);
            if (await repository.FindAsync(community, input.BudgetStart, period, input.DueDate, actor, ct) is not null)
                return Outcome<DueMonthReview>.Fail(Failure.Conflict);
            var (review, _) = await BuildReviewAsync(community, input, actor, ct);
            return review;
        }, ct);

    public Task<Outcome<Guid>> ConfirmAsync(Guid community, ConfirmDueMonth input, CancellationToken ct) =>
        WithinSnapshotAsync(community, true, async actor =>
        {
            if (input.Month is null || !TryPeriod(input.Month, out var period) || input.ReviewToken is not { Length: 64 } ||
                input.Payers is null || input.Payers.Any(row => row is null || row.PropertyId == Guid.Empty || row.OwnershipId == Guid.Empty) ||
                input.Payers.Select(row => row.PropertyId).Distinct().Count() != input.Payers.Count)
                return Outcome<Guid>.Fail(Failure.Invalid);

            var requestHash = Fingerprint(input with { Payers = input.Payers.OrderBy(row => row.PropertyId).ToList() });
            var month = input.Month;
            var existing = await repository.FindAsync(community, month.BudgetStart, period, month.DueDate, actor, ct);
            if (existing is not null)
                return existing.RequestHash == requestHash ? Outcome<Guid>.Success(existing.Id) : Outcome<Guid>.Fail(Failure.Conflict);

            var (result, revision) = await BuildReviewAsync(community, month, actor, ct);
            if (result.Value is not { } review) return new(default, result.Error, result.ValidationErrors);
            if (review.ReviewToken != input.ReviewToken) return Outcome<Guid>.Fail(Failure.Conflict);

            var choices = input.Payers.ToDictionary(row => row.PropertyId, row => row.OwnershipId);
            var rows = new List<DuePropertyEntry>();
            foreach (var item in review.Properties)
            {
                var row = item.Due;
                var ordinary = decimal.Parse(row.Amounts.Ordinary, CultureInfo.InvariantCulture);
                var reserve = decimal.Parse(row.Amounts.Reserve, CultureInfo.InvariantCulture);
                var selected = choices.Remove(row.PropertyId, out var id)
                    ? item.Payers.SingleOrDefault(payer => payer.Id == id)
                    : item.Payers.Count == 1 ? item.Payers[0] : null;
                if ((ordinary + reserve > 0) != (selected is not null))
                    return Outcome<Guid>.Invalid("payers", "dues.payers.required");
                if (id != Guid.Empty && selected is null)
                    return Outcome<Guid>.Invalid("payers", "dues.payers.required");
                rows.Add(new(row.PropertyId, row.PropertyName, ordinary, reserve, selected?.Id, selected?.Name));
            }
            if (choices.Count > 0) return Outcome<Guid>.Invalid("payers", "dues.payers.required");

            var entry = new DueMonthEntry(Guid.NewGuid(), month.BudgetStart, month.BudgetVersion, period, month.DueDate,
                revision, review.Preview.CollectionAccount.Name, review.Preview.ReserveAccount?.Name, clock.GetUtcNow());
            return await repository.InsertAsync(community, entry, requestHash, rows, actor, ct)
                ? Outcome<Guid>.Success(entry.Id) : Outcome<Guid>.Fail(Failure.Conflict);
        }, ct);

    private async Task<(Outcome<DueMonthReview> Review, int Revision)> BuildReviewAsync(Guid community, DueMonthInput input,
        Guid actor, CancellationToken ct)
    {
        var saved = await settings.ReadAsync(community, input.BudgetStart, input.BudgetVersion, actor, ct);
        if (saved.CollectionAccountId is not Guid collection)
            return (Outcome<DueMonthReview>.Invalid("settings", "dues.settings.required"), 0);

        var history = await repository.AmountsAsync(community, input.BudgetStart, actor, ct);
        var preview = await calculator.PreviewAsync(community,
            new(input.BudgetStart, input.BudgetVersion, input.DueDate, collection, saved.ReserveAccountId, saved.Rules), history, ct);
        if (preview.Value is not { } value) return (new(default, preview.Error, preview.ValidationErrors), saved.Revision);
        if (value.Totals.Total == "0.00" && history.Count == 0)
            return (Outcome<DueMonthReview>.Invalid("amount", "dues.month.zero"), saved.Revision);

        var payable = value.Properties.Where(row => row.Amounts.Total != "0.00").Select(row => row.PropertyId).ToList();
        var options = await receipts.OptionsForPropertiesAsync(community, payable, actor, input.DueDate, ct);
        var properties = value.Properties.Select(row => new DuePropertyReview(row, options.GetValueOrDefault(row.PropertyId) ?? [])).ToList();
        var token = Fingerprint(new { input, saved, value, properties });
        return (Outcome<DueMonthReview>.Success(new(value, properties, token)), saved.Revision);
    }

    private Task<Outcome<T>> WithinSnapshotAsync<T>(Guid community, bool writing, Func<Guid, Task<Outcome<T>>> operation,
        CancellationToken ct) => CurrentUserId is Guid actor
        ? repository.WithinSnapshotAsync(community, actor, writing, () => operation(actor), ct)
        : Task.FromResult(Outcome<T>.Fail(Failure.Unauthorized));

    private static bool TryPeriod(DueMonthInput month, out int period)
    {
        period = -1;
        if (month.BudgetStart == default || month.BudgetStart.Year == 9999 || month.BudgetVersion < 1 ||
            month.DueDate < month.BudgetStart || month.DueDate >= month.BudgetStart.AddYears(1)) return false;
        period = MonthlyDues.Period(month.BudgetStart, month.DueDate);
        return true;
    }

    private static string Fingerprint<T>(T value) => Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(value)));
}
