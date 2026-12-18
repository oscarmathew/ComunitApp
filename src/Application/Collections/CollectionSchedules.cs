using ComunitApp.Application.Common;
using ComunitApp.Application.Identity;
using ComunitApp.Domain.Banking;

namespace ComunitApp.Application.Collections;

/// <param name="ConfirmationReference">Reference of the bank's written confirmation; null keeps the values a simulation.</param>
public sealed record SaveCollectionSchedule(int ExpectedVersion, int LeadBusinessDays, int SafetyBusinessDays,
    TimeOnly Cutoff, string TimeZoneId, string Calendar, int Signatures, string? ConfirmationReference);

public sealed record CollectionScheduleTerms(int LeadBusinessDays, int SafetyBusinessDays, TimeOnly Cutoff,
    string TimeZoneId, string Calendar, int Signatures, string? ConfirmationReference, Guid UpdatedBy,
    string? UpdatedByName, DateTimeOffset UpdatedAt)
{
    public bool Confirmed => ConfirmationReference is not null;
}

/// <summary>Dates computed with the stored terms. A simulation is informative until the bank confirms the terms.</summary>
public sealed record CollectionScheduleCheck(DateOnly EarliestCollectionDate, DateOnly? CollectionDate,
    DateTimeOffset? Deadline, bool? BusinessDay, bool? Late);

public sealed record CollectionScheduleView(Guid AccountId, string AccountName, int Version,
    CollectionScheduleTerms? Terms, CollectionScheduleCheck? Check);

public interface ICollectionScheduleRepository
{
    Task<CollectionScheduleView?> GetAsync(Guid community, Guid account, Guid actor, CancellationToken ct);
    Task<Outcome<int>> SaveAsync(Guid community, Guid account, Guid actor, SaveCollectionSchedule input, CancellationToken ct);
}

public sealed class CollectionScheduleService(ICurrentAccount current, ICollectionScheduleRepository repository, TimeProvider time)
    : BaseLogic(current)
{
    public async Task<Outcome<CollectionScheduleView>> GetAsync(Guid community, Guid account, DateOnly? collectionDate,
        CancellationToken ct)
    {
        if (CurrentUserId is not Guid actor) return Outcome<CollectionScheduleView>.Fail(Failure.Unauthorized);
        var view = await repository.GetAsync(community, account, actor, ct);
        if (view is null) return Outcome<CollectionScheduleView>.Fail(Failure.NotFound);
        if (view.Terms is not { } terms) return Outcome<CollectionScheduleView>.Success(view);

        var schedule = new CollectionSchedule(terms.LeadBusinessDays, terms.SafetyBusinessDays, terms.Cutoff,
            terms.TimeZoneId, terms.Calendar);
        var now = time.GetUtcNow();
        var earliest = schedule.EarliestCollectionDate(now);
        var check = collectionDate is DateOnly date
            ? new CollectionScheduleCheck(earliest, date, schedule.Deadline(date), schedule.IsBusinessDay(date),
                now >= schedule.Deadline(date))
            : new CollectionScheduleCheck(earliest, null, null, null, null);
        return Outcome<CollectionScheduleView>.Success(view with { Check = check });
    }

    public Task<Outcome<int>> SaveAsync(Guid community, Guid account, SaveCollectionSchedule input, CancellationToken ct)
    {
        if (CurrentUserId is not Guid actor) return Task.FromResult(Outcome<int>.Fail(Failure.Unauthorized));
        if (input.ExpectedVersion is < 0 or int.MaxValue)
            return Invalid("expectedVersion", "sepa.schedule.version.invalid");
        if (input.LeadBusinessDays is < 0 or > CollectionSchedule.MaxLeadBusinessDays)
            return Invalid("leadBusinessDays", "sepa.schedule.lead.invalid");
        if (input.SafetyBusinessDays is < 0 or > CollectionSchedule.MaxSafetyBusinessDays)
            return Invalid("safetyBusinessDays", "sepa.schedule.safety.invalid");
        if (input.Cutoff.Second != 0 || input.Cutoff.Millisecond != 0 || input.Cutoff.Microsecond != 0)
            return Invalid("cutoff", "sepa.schedule.cutoff.invalid");
        // IANA identifiers only, so the stored value resolves the same way on Windows and Linux.
        var zone = input.TimeZoneId?.Trim();
        if (zone is not { Length: > 0 and <= 64 } || !TimeZoneInfo.TryConvertIanaIdToWindowsId(zone, out _) ||
            !TimeZoneInfo.TryFindSystemTimeZoneById(zone, out _))
            return Invalid("timeZoneId", "sepa.schedule.timeZone.invalid");
        if (!CollectionCalendars.IsKnown(input.Calendar))
            return Invalid("calendar", "sepa.schedule.calendar.invalid");
        if (input.Signatures is < 1 or > 5)
            return Invalid("signatures", "sepa.schedule.signatures.invalid");
        var reference = string.IsNullOrWhiteSpace(input.ConfirmationReference) ? null : input.ConfirmationReference.Trim();
        if (reference is { Length: > 200 })
            return Invalid("confirmationReference", "sepa.schedule.confirmation.invalid");
        return repository.SaveAsync(community, account, actor,
            input with { TimeZoneId = zone, ConfirmationReference = reference }, ct);
    }

    private static Task<Outcome<int>> Invalid(string field, string code) =>
        Task.FromResult(Outcome<int>.Invalid(field, code));
}
