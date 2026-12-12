using ComunitApp.Application.Common;
using ComunitApp.Application.Communities;
using ComunitApp.Application.Identity;
using ComunitApp.Domain.Allocation;
using ComunitApp.Domain.Assessments;
using ComunitApp.Domain.Expenses;

namespace ComunitApp.Application.Assessments;

public sealed record AgreementInput(Guid RequestId, DateOnly MeetingDate, string Reference, string Concept, string Fingerprint, AssessmentPreviewInput Calculation);
public sealed record AgreementSummary(Guid Id, DateOnly MeetingDate, string Reference, string Concept, string Amount);
public sealed record AssessmentAgreement(AgreementSummary Summary, Guid RuleId, AssessmentPreview Snapshot, Guid Actor, DateTimeOffset RecordedAt, bool InstallmentsGenerated = false);
public sealed record PropertyInstallment(Guid PropertyId, string PropertyName, DateOnly DueDate, string Amount, Guid? ReceiptId, string? PayerName, string? Remaining = null);
public interface IAssessmentAgreementRepository
{
    Task<Outcome<bool>> StoreInstallmentsAsync(Guid community, Guid agreement, Guid actor, IEnumerable<InstallmentAllocation> schedule, CancellationToken ct);
    Task<List<PropertyInstallment>> InstallmentsAsync(Guid community, Guid agreement, int number, Guid actor, CancellationToken ct);
    Task<List<AgreementSummary>> ListAsync(Guid community, Guid actor, PageQuery page, CancellationToken ct);
    Task<AssessmentAgreement?> FindAsync(Guid community, Guid id, Guid actor, CancellationToken ct);
    Task<Outcome<Guid>> InsertAsync(Guid community, AssessmentAgreement agreement, CancellationToken ct);
}

public sealed class AssessmentAgreementService(ICurrentAccount account, ICommunityAccessPolicy access, AssessmentPreviewService preview,
    IAssessmentAgreementRepository repository, TimeProvider clock) : BaseLogic(account)
{
    private async Task<Outcome<T>> Within<T>(Guid community, Func<Guid, Task<Outcome<T>>> action, CancellationToken ct)
    {
        if (CurrentUserId is not Guid actor) return Outcome<T>.Fail(Failure.Unauthorized);
        if (!await access.CanAdministerAsync(community, ct)) return Outcome<T>.Fail(Failure.NotFound);
        return await action(actor);
    }
    public Task<Outcome<PageWindow<AgreementSummary>>> ListAsync(Guid community, int page, CancellationToken ct) =>
        Within(community, async actor =>
        {
            var query = new PageQuery(page, 25, IncludeNext: true);
            var invalid = Validation.Check<PageWindow<AgreementSummary>, PageQuery>(new PageQueryValidator(), query);
            if (invalid is not null) return invalid;
            return Outcome<PageWindow<AgreementSummary>>.Success(PageWindow<AgreementSummary>.From(
                await repository.ListAsync(community, actor, query, ct), page, query.PageSize));
        }, ct);
    public Task<Outcome<AssessmentAgreement>> GetAsync(Guid community, Guid id, CancellationToken ct) =>
        Within(community, async actor => await repository.FindAsync(community, id, actor, ct) is { } agreement
            ? Outcome<AssessmentAgreement>.Success(agreement) : Outcome<AssessmentAgreement>.Fail(Failure.NotFound), ct);

    public Task<Outcome<bool>> GenerateAsync(Guid community, Guid id, CancellationToken ct) =>
        Within(community, async actor =>
        {
            var agreement = await repository.FindAsync(community, id, actor, ct);
            if (agreement is null) return Outcome<bool>.Fail(Failure.NotFound);
            if (agreement.InstallmentsGenerated) return Outcome<bool>.Success(true);
            var balances = agreement.Snapshot.Allocation.Shares.Select(share =>
            {
                if (!EuroMoney.TryParse(share.Amount, out var amount, signed: true))
                    throw new InvalidOperationException("Invalid approved property amount.");
                return new AllocationShareInput(share.PropertyId, share.PropertyName, amount);
            }).ToArray();
            var schedule = PropertyInstallments.Generate(balances, agreement.Snapshot.Installments);
            return await repository.StoreInstallmentsAsync(community, id, actor, schedule, ct);
        }, ct);

    public Task<Outcome<List<PropertyInstallment>>> InstallmentAsync(Guid community, Guid id, int number, CancellationToken ct) =>
        Within(community, async actor =>
        {
            var rows = await repository.InstallmentsAsync(community, id, number, actor, ct);
            return rows.Count == 0 ? Outcome<List<PropertyInstallment>>.Fail(Failure.NotFound) : Outcome<List<PropertyInstallment>>.Success(rows);
        }, ct);

    public Task<Outcome<Guid>> ConfirmAsync(Guid community, AgreementInput input, CancellationToken ct) =>
        Within(community, async actor =>
        {
            if (input.RequestId == Guid.Empty || input.MeetingDate == default || string.IsNullOrWhiteSpace(input.Reference) ||
                input.Reference.Trim().Length > 200 || string.IsNullOrWhiteSpace(input.Concept) || input.Concept.Trim().Length > 200 ||
                input.Fingerprint is not { Length: 64 } || input.Calculation is null)
                return Outcome<Guid>.Fail(Failure.Invalid);
            var snapshot = await preview.PreviewAsync(community, input.Calculation, ct);
            if (snapshot.Error is not null) return new Outcome<Guid>(default, snapshot.Error, snapshot.ValidationErrors);
            if (snapshot.Value!.Fingerprint != input.Fingerprint) return Outcome<Guid>.Fail(Failure.Conflict);
            var summary = new AgreementSummary(input.RequestId, input.MeetingDate, input.Reference.Trim(), input.Concept.Trim(), snapshot.Value.Allocation.Amount);
            return await repository.InsertAsync(community, new(summary, input.Calculation.RuleId, snapshot.Value, actor, clock.GetUtcNow()), ct);
        }, ct);
}
