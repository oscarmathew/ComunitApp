using ComunitApp.Application.Common;
using ComunitApp.Application.Communities;
using ComunitApp.Application.Identity;
using ComunitApp.Domain.Banking;

namespace ComunitApp.Application.Collections;

public sealed record RegisterSepaMandate(
    Guid RequestId, Guid PersonId, string CreditorIdentifier, string Reference, DateOnly SignedOn,
    string Iban, string EvidenceReference)
{
    public override string ToString() => nameof(RegisterSepaMandate);
}

public sealed record RevokeSepaMandate(string Reason);
public sealed record SepaMandateView(
    Guid Id, Guid PersonId, string CreditorIdentifier, string Reference, DateOnly SignedOn,
    string MaskedIban, string EvidenceReference, Guid CreatedBy, DateTimeOffset CreatedAt,
    Guid? RevokedBy, DateTimeOffset? RevokedAt, string? RevocationReason);

public interface ISepaMandateRepository
{
    Task<IReadOnlyList<SepaMandateView>> ListAsync(Guid community, Guid actor, Guid person, PageQuery page, CancellationToken ct);
    Task<Outcome<SepaMandateView>> RegisterAsync(Guid community, Guid actor, RegisterSepaMandate input, DateTimeOffset now, CancellationToken ct);
    Task<Outcome<SepaMandateView>> RevokeAsync(Guid community, Guid actor, Guid id, string reason, DateTimeOffset now, CancellationToken ct);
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

        return await repository.RegisterAsync(community, actor, input with { Iban = iban, EvidenceReference = evidence }, now, ct);
    }

    public async Task<Outcome<SepaMandateView>> RevokeAsync(Guid community, Guid id, RevokeSepaMandate input, CancellationToken ct)
    {
        if (CurrentUserId is not Guid actor || !await access.CanAdministerAsync(community, ct))
            return Outcome<SepaMandateView>.Fail(Failure.NotFound);
        if (input.Reason?.Trim() is not { Length: > 0 and <= 200 } reason)
            return Outcome<SepaMandateView>.Invalid("reason", "sepa.mandate.revocation.invalid");
        return await repository.RevokeAsync(community, actor, id, reason, time.GetUtcNow(), ct);
    }
}
