using ComunitApp.Application.Common;
using ComunitApp.Application.Communities;
using ComunitApp.Application.Identity;
using ComunitApp.Domain.Banking;
using ComunitApp.Domain.Expenses;

namespace ComunitApp.Application.Collections;

public sealed record SepaBatchItemInput(Guid Id, Guid Property, string Kind, int Version, Guid MandateId,
    string Amount, string PayerName);
public sealed record SepaBatchInput(Guid RequestId, string CreditorIdentifier, DateOnly From, DateOnly To,
    DateOnly CollectionDate, int ProfileVersion, IReadOnlyList<SepaBatchItemInput>? Items);
public sealed record SepaBatchCancellationInput(int Version, string? Reason, bool ConfirmedNotUploaded = false);

public sealed record SepaBankInput(int Version, string State, DateOnly BankDate, string Reference, string Evidence);
public sealed record SepaBankEvent(int Version, string State, DateOnly BankDate, string Reference, string Evidence,
    Guid Actor, DateTimeOffset RecordedAt);

public sealed record SepaCloseInput(string Revision, bool Confirmed);
public sealed record SepaClosure(string Revision, Guid Actor, DateTimeOffset RecordedAt);
public sealed record SepaClosureReview(string Status, string Revision, bool CanClose, IReadOnlyList<SepaClosure> History);

public sealed record SepaBatchSummary(Guid Id, string State, int Version, DateOnly From, DateOnly To,
    DateOnly CollectionDate, int ItemCount, string Total, DateTimeOffset CreatedAt, string? ClosureStatus = null);
// BatchVersion is the batch revision the administrator reviewed; a bank change in between makes the input stale.
public sealed record SepaOrderInput(int Version, string Kind, Guid? Allocation, Guid? BankReturn,
    string Evidence, string Reason, bool Confirmed, int BatchVersion = 0);
public sealed record SepaOrderEvent(Guid Line, int Version, string Kind, Guid? Allocation, Guid? BankReturn,
    string Evidence, string Reason, Guid Actor, DateTimeOffset RecordedAt, string? ActorName = null);
// BankReference is the statement reference (or its description when empty), so equal credits on one day can be told apart.
public sealed record SepaOrderPayment(Guid Line, Guid Allocation, DateOnly PaidOn, string CreditAmount,
    Guid SourceRow, Guid? BankReturn, string? ReturnReason, string AllocatedAmount = "", string BankReference = "",
    int RowNumber = 0);
public sealed record SepaOrder(string EndToEndId, string? Remaining, IReadOnlyList<SepaOrderEvent> History,
    IReadOnlyList<SepaOrderPayment> Payments);
public sealed record SepaBatchLine(Guid Id, Guid Property, string Kind, string PropertyName, int Version,
    string PayerName, string MandateReference, string MaskedIban, string Amount, bool Released, bool Changed, string? Concept = null, SepaOrder? Order = null,
    string? DebtorName = null, string? Issue = null, int? HolderVersion = null, bool DebtorReconstructed = false);
public sealed record SepaBatchDetail(Guid Id, string State, int Version, int ProfileVersion, string CreditorName,
    string CreditorIdentifier, string BankAccountName, string MaskedIban, DateOnly From, DateOnly To,
    DateOnly CollectionDate, int ItemCount, string Total, Guid CreatedBy, DateTimeOffset CreatedAt,
    string? CancellationReason, DateTimeOffset? CancelledAt, IReadOnlyList<SepaBatchLine> Items, bool ProfileChanged, string? Sha256 = null,
    IReadOnlyList<SepaBankEvent>? BankEvents = null, SepaClosureReview? Closure = null);

public interface ISepaBatchRepository
{
    Task<Outcome<SepaBatchDetail>> SaveAsync(Guid community, Guid actor, SepaBatchInput input, CancellationToken ct);
    Task<Outcome<IReadOnlyList<SepaBatchSummary>>> ListAsync(Guid community, Guid actor, CancellationToken ct);
    Task<Outcome<SepaBatchDetail>> ReadAsync(Guid community, Guid actor, Guid batch, CancellationToken ct);
    Task<Outcome<SepaBatchDetail>> CloseAsync(Guid community, Guid actor, Guid batch, SepaCloseInput input, CancellationToken ct);
    Task<Outcome<SepaBatchDetail>> RecordOrderAsync(Guid community, Guid actor, Guid batch, Guid line, SepaOrderInput input, CancellationToken ct);
    Task<Outcome<SepaBatchDetail>> RecordBankEventAsync(Guid community, Guid actor, Guid batch, SepaBankInput input, CancellationToken ct);
    Task<Outcome<SepaBatchDetail>> CancelAsync(Guid community, Guid actor, Guid batch, int version, string reason,
        CancellationToken ct, bool confirmedNotUploaded = false);
}

/// <summary>
/// Saved SEPA batch drafts. A draft reserves its receipts until it is cancelled; the repository
/// re-reads the candidates under the community lock and rejects any difference from the reviewed selection.
/// </summary>
public sealed class SepaBatchService(
    ISepaBatchRepository repository, ICommunityAccessPolicy access, ICurrentAccount current) : BaseLogic(current)
{
    public const int MaxItems = 5000;
    public const int ReasonMaxLength = 1000;
    public const string Ordinary = "Ordinary";
    public const string Assessment = "Assessment";

    public async Task<Outcome<SepaBatchDetail>> SaveAsync(Guid community, SepaBatchInput input, CancellationToken ct)
    {
        if (await ActorAsync(community, ct) is not Guid actor) return Outcome<SepaBatchDetail>.Fail(Failure.NotFound);
        if (input.RequestId == Guid.Empty)
            return Outcome<SepaBatchDetail>.Invalid("requestId", "sepa.batch.requestId.invalid");
        if (!SpanishSepaData.IsPartyIdentifier(input.CreditorIdentifier))
            return Outcome<SepaBatchDetail>.Invalid("creditorIdentifier", "sepa.creditorIdentifier.invalid");
        if (input.From == default || input.From > input.To || input.To > input.CollectionDate)
            return Outcome<SepaBatchDetail>.Invalid("dates", "sepa.batch.dates.invalid");
        if (input.ProfileVersion < 1)
            return Outcome<SepaBatchDetail>.Invalid("profileVersion", "sepa.batch.profile.required");
        if (input.Items is not { Count: > 0 } items)
            return Outcome<SepaBatchDetail>.Invalid("items", "sepa.batch.empty");
        if (items.Count > MaxItems)
            return Outcome<SepaBatchDetail>.Invalid("items", "sepa.batch.tooMany");
        if (items.Any(item => item is null || item.Kind is not (Ordinary or Assessment) || item.Version < 1 ||
                item.Id == Guid.Empty || item.Property == Guid.Empty || item.MandateId == Guid.Empty ||
                string.IsNullOrWhiteSpace(item.PayerName) || !EuroMoney.TryParse(item.Amount, out var amount) || amount <= 0) ||
            items.DistinctBy(item => (item.Kind, item.Property, item.Id)).Count() != items.Count)
            return Outcome<SepaBatchDetail>.Invalid("items", "sepa.batch.items.invalid");

        return await repository.SaveAsync(community, actor, input, ct);
    }

    public async Task<Outcome<IReadOnlyList<SepaBatchSummary>>> ListAsync(Guid community, CancellationToken ct) =>
        await ActorAsync(community, ct) is Guid actor
            ? await repository.ListAsync(community, actor, ct)
            : Outcome<IReadOnlyList<SepaBatchSummary>>.Fail(Failure.NotFound);

    public async Task<Outcome<SepaBatchDetail>> ReadAsync(Guid community, Guid batch, CancellationToken ct) =>
        await ActorAsync(community, ct) is Guid actor
            ? await repository.ReadAsync(community, actor, batch, ct)
            : Outcome<SepaBatchDetail>.Fail(Failure.NotFound);

    public async Task<Outcome<SepaBatchDetail>> CloseAsync(Guid community, Guid batch, SepaCloseInput input, CancellationToken ct)
    {
        if (await ActorAsync(community, ct) is not Guid actor) return Outcome<SepaBatchDetail>.Fail(Failure.NotFound);
        if (!input.Confirmed || input.Revision is not { Length: 64 } || !input.Revision.All(char.IsAsciiHexDigit))
            return Outcome<SepaBatchDetail>.Fail(Failure.Invalid);
        return await repository.CloseAsync(community, actor, batch, input, ct);
    }

    public async Task<Outcome<SepaBatchDetail>> RecordOrderAsync(Guid community, Guid batch, Guid line,
        SepaOrderInput input, CancellationToken ct)
    {
        if (await ActorAsync(community, ct) is not Guid actor) return Outcome<SepaBatchDetail>.Fail(Failure.NotFound);
        if (!input.Confirmed || input.Version < 0 || input.BatchVersion < 1 ||
            input.Kind is not ("Matched" or "Rejected" or "Cancelled" or "Returned" or "Corrected") ||
            (input.Kind == "Matched") != input.Allocation.HasValue ||
            (input.Kind == "Returned") != input.BankReturn.HasValue ||
            string.IsNullOrWhiteSpace(input.Evidence) || input.Evidence.Length > 250 ||
            string.IsNullOrWhiteSpace(input.Reason) || input.Reason.Length > 1000 ||
            input.Reason.Contains('\0') || input.Evidence.Any(char.IsControl))
            return Outcome<SepaBatchDetail>.Fail(Failure.Invalid);
        return await repository.RecordOrderAsync(community, actor, batch, line,
            input with { Evidence = input.Evidence.Trim(), Reason = input.Reason.Trim() }, ct);
    }

    public async Task<Outcome<SepaBatchDetail>> RecordBankEventAsync(
        Guid community, Guid batch, SepaBankInput input, CancellationToken ct)
    {
        if (await ActorAsync(community, ct) is not Guid actor) return Outcome<SepaBatchDetail>.Fail(Failure.NotFound);
        if (input.Version < 1 || input.State is not ("Uploaded" or "PendingApproval" or "Submitted") ||
            input.BankDate == default || string.IsNullOrWhiteSpace(input.Reference) || input.Reference.Length > 140 ||
            string.IsNullOrWhiteSpace(input.Evidence) || input.Evidence.Length > 250 ||
            input.Reference.Any(char.IsControl) || input.Evidence.Any(char.IsControl))
            return Outcome<SepaBatchDetail>.Fail(Failure.Invalid);
        return await repository.RecordBankEventAsync(community, actor, batch,
            input with { Reference = input.Reference.Trim(), Evidence = input.Evidence.Trim() }, ct);
    }

    public async Task<Outcome<SepaBatchDetail>> CancelAsync(
        Guid community, Guid batch, SepaBatchCancellationInput input, CancellationToken ct)
    {
        if (await ActorAsync(community, ct) is not Guid actor) return Outcome<SepaBatchDetail>.Fail(Failure.NotFound);
        var reason = input.Reason?.Trim();
        if (string.IsNullOrEmpty(reason) || reason.Length > ReasonMaxLength)
            return Outcome<SepaBatchDetail>.Invalid("reason", "sepa.batch.cancellation.reason.invalid");
        if (input.Version < 1) return Outcome<SepaBatchDetail>.Invalid("version", "sepa.batch.version.invalid");
        return await repository.CancelAsync(community, actor, batch, input.Version, reason, ct, input.ConfirmedNotUploaded);
    }

    private async Task<Guid?> ActorAsync(Guid community, CancellationToken ct) =>
        CurrentUserId is Guid actor && await access.CanAdministerAsync(community, ct) ? actor : null;
}
