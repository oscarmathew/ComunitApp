using ComunitApp.Application.Common;
using ComunitApp.Application.Communities;
using ComunitApp.Application.Identity;
using ComunitApp.Domain.Banking;

namespace ComunitApp.Application.Collections;

// HolderName is the debtor accredited by the mandate; it may differ from the owner or the receipt payer.
public sealed record RegisterSepaMandate(
    Guid RequestId, Guid PersonId, string CreditorIdentifier, string Reference, DateOnly SignedOn,
    string Iban, string EvidenceReference, string? HolderName = null)
{
    public override string ToString() => nameof(RegisterSepaMandate);
}

public sealed record RevokeSepaMandate(string Reason);
// Version is the holder version the administrator reviewed (0 for a mandate without a verified holder).
public sealed record ChangeSepaMandateHolder(Guid RequestId, int Version, string Name, string EvidenceReference,
    string? Reason, bool Verified);
public sealed record SepaMandateHolderView(int Version, string Name, string EvidenceReference, string? Reason,
    Guid Actor, string? ActorName, DateTimeOffset RecordedAt);
public sealed record SepaMandateView(
    Guid Id, Guid PersonId, string CreditorIdentifier, string Reference, DateOnly SignedOn,
    string MaskedIban, string EvidenceReference, Guid CreatedBy, DateTimeOffset CreatedAt,
    Guid? RevokedBy, DateTimeOffset? RevokedAt, string? RevocationReason, string? HolderName = null, int HolderVersion = 0);

public interface ISepaMandateRepository
{
    Task<IReadOnlyList<SepaMandateView>> ListAsync(Guid community, Guid actor, Guid person, PageQuery page, CancellationToken ct);
    Task<Outcome<SepaMandateView>> RegisterAsync(Guid community, Guid actor, RegisterSepaMandate input, DateTimeOffset now, CancellationToken ct);
    Task<Outcome<SepaMandateView>> RevokeAsync(Guid community, Guid actor, Guid id, string reason, DateTimeOffset now, CancellationToken ct);
    Task<Outcome<SepaMandateView>> ChangeHolderAsync(Guid community, Guid actor, Guid id, ChangeSepaMandateHolder input,
        DateTimeOffset now, CancellationToken ct);
    Task<Outcome<IReadOnlyList<SepaMandateHolderView>>> HoldersAsync(Guid community, Guid actor, Guid id, CancellationToken ct);
}

public sealed class SepaMandateService(
    ISepaMandateRepository repository, ICommunityAccessPolicy access, ICurrentAccount current, TimeProvider time)
    : BaseLogic(current)
{
    public async Task<Outcome<PageWindow<SepaMandateView>>> ListAsync(
        Guid community, Guid person, PageQuery page, CancellationToken ct)
    {
        if (CurrentUserId is not Guid actor || !await access.CanAdministerAsync(community, ct))
            return Outcome<PageWindow<SepaMandateView>>.Fail(Failure.NotFound);
        var invalid = Validation.Check<PageWindow<SepaMandateView>, PageQuery>(new PageQueryValidator(), page);
        if (invalid is not null) return invalid;
        var rows = await repository.ListAsync(community, actor, person, page with { IncludeNext = true }, ct);
        return Outcome<PageWindow<SepaMandateView>>.Success(PageWindow<SepaMandateView>.From(rows, page.Page, page.PageSize));
    }

    public async Task<Outcome<SepaMandateView>> RegisterAsync(Guid community, RegisterSepaMandate input, CancellationToken ct)
    {
        if (CurrentUserId is not Guid actor || !await access.CanAdministerAsync(community, ct))
            return Outcome<SepaMandateView>.Fail(Failure.NotFound);
        var now = time.GetUtcNow();
        if (input.RequestId == Guid.Empty || input.PersonId == Guid.Empty ||
            input.SignedOn == default)
            return Outcome<SepaMandateView>.Fail(Failure.Invalid);
        if (!SpanishSepaData.IsPartyIdentifier(input.CreditorIdentifier))
            return Outcome<SepaMandateView>.Invalid("creditorIdentifier", "sepa.creditorIdentifier.invalid");
        if (!SpanishSepaData.IsReference(input.Reference))
            return Outcome<SepaMandateView>.Invalid("reference", "sepa.mandate.reference.invalid");
        var iban = SpanishSepaData.NormalizeIban(input.Iban);
        if (iban is null)
            return Outcome<SepaMandateView>.Invalid("iban", "sepa.iban.invalid");
        if (input.EvidenceReference?.Trim() is not { Length: > 0 and <= 200 } evidence)
            return Outcome<SepaMandateView>.Invalid("evidenceReference", "sepa.mandate.evidence.invalid");
        if (Holder(input.HolderName) is not { } holder)
            return Outcome<SepaMandateView>.Invalid("holderName", "sepa.mandate.holder.invalid");

        return await repository.RegisterAsync(community, actor,
            input with { Iban = iban, EvidenceReference = evidence, HolderName = holder }, now, ct);
    }

    public async Task<Outcome<SepaMandateView>> ChangeHolderAsync(Guid community, Guid id, ChangeSepaMandateHolder input,
        CancellationToken ct)
    {
        if (CurrentUserId is not Guid actor || !await access.CanAdministerAsync(community, ct))
            return Outcome<SepaMandateView>.Fail(Failure.NotFound);
        if (input.RequestId == Guid.Empty || input.Version < 0 || !input.Verified)
            return Outcome<SepaMandateView>.Fail(Failure.Invalid);
        if (Holder(input.Name) is not { } name)
            return Outcome<SepaMandateView>.Invalid("name", "sepa.mandate.holder.invalid");
        if (input.EvidenceReference?.Trim() is not { Length: > 0 and <= 200 } evidence)
            return Outcome<SepaMandateView>.Invalid("evidenceReference", "sepa.mandate.evidence.invalid");
        var reason = input.Reason?.Trim();
        if (reason is { Length: > 200 } || (input.Version > 0 && string.IsNullOrEmpty(reason)))
            return Outcome<SepaMandateView>.Invalid("reason", "sepa.mandate.holder.reason.invalid");
        return await repository.ChangeHolderAsync(community, actor, id,
            input with { Name = name, EvidenceReference = evidence, Reason = string.IsNullOrEmpty(reason) ? null : reason },
            time.GetUtcNow(), ct);
    }

    public async Task<Outcome<IReadOnlyList<SepaMandateHolderView>>> HoldersAsync(Guid community, Guid id, CancellationToken ct)
    {
        if (CurrentUserId is not Guid actor || !await access.CanAdministerAsync(community, ct))
            return Outcome<IReadOnlyList<SepaMandateHolderView>>.Fail(Failure.NotFound);
        return await repository.HoldersAsync(community, actor, id, ct);
    }

    // The stored name keeps the original spelling; it must also be writable to a SEPA file once transliterated.
    private static string? Holder(string? value) =>
        value?.Trim() is { Length: > 0 and <= SpanishSepaData.PartyNameLength } name &&
        SpanishSepaData.NormalizeText(name, SpanishSepaData.PartyNameLength) is not null ? name : null;

    public async Task<Outcome<SepaMandateView>> RevokeAsync(Guid community, Guid id, RevokeSepaMandate input, CancellationToken ct)
    {
        if (CurrentUserId is not Guid actor || !await access.CanAdministerAsync(community, ct))
            return Outcome<SepaMandateView>.Fail(Failure.NotFound);
        if (input.Reason?.Trim() is not { Length: > 0 and <= 200 } reason)
            return Outcome<SepaMandateView>.Invalid("reason", "sepa.mandate.revocation.invalid");
        return await repository.RevokeAsync(community, actor, id, reason, time.GetUtcNow(), ct);
    }
}
