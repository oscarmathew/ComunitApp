using ComunitApp.Application.Collections;
using ComunitApp.Application.Common;
using ComunitApp.Domain.Banking;
using ComunitApp.Infrastructure.Finance;
using ComunitApp.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;

namespace ComunitApp.Infrastructure.Collections;

public sealed class SepaMandateRepository(CommunityDbContext db, SepaIbanProtection protection)
    : BaseRepository<SepaMandate>(db), ISepaMandateRepository
{
    private IQueryable<SepaMandate> Authorized(Guid community, Guid actor) =>
        ReadOnlyQuery.Where(row => row.CommunityId == community && Context.CanAdminister(community, actor));

    public async Task<IReadOnlyList<SepaMandateView>> ListAsync(
        Guid community, Guid actor, Guid person, PageQuery page, CancellationToken ct) =>
        (await Authorized(community, actor).Where(row => row.PersonId == person)
            .OrderByDescending(row => row.CreatedAt).ThenBy(row => row.Id).Skip(page.Offset).Take(page.Limit)
            .Select(row => new SepaMandateView(row.Id, row.PersonId, row.CreditorIdentifier, row.Reference, row.SignedOn,
                "•••• " + row.IbanEnding, row.EvidenceReference, row.CreatedBy, row.CreatedAt, row.RevokedBy,
                row.RevokedAt, row.RevocationReason)).ToListAsync(ct));

    public async Task<Outcome<SepaMandateView>> RegisterAsync(
        Guid community, Guid actor, RegisterSepaMandate input, DateTimeOffset now, CancellationToken ct)
    {
        await using var tx = await Context.Database.BeginTransactionAsync(ct);
        await FinancialPersistence.LockAsync(Context, community, ct);
        var zone = await Context.Communities.Where(row => row.Id == community && Context.CanAdminister(community, actor))
            .Select(row => row.TimeZoneId).SingleOrDefaultAsync(ct);
        if (zone is null) return Outcome<SepaMandateView>.Fail(Failure.NotFound);
        var existing = await Authorized(community, actor).SingleOrDefaultAsync(row => row.Id == input.RequestId, ct);
        if (existing is not null)
        {
            var same = existing.CreatedBy == actor && existing.PersonId == input.PersonId &&
                existing.CreditorIdentifier == input.CreditorIdentifier && existing.Reference == input.Reference &&
                existing.SignedOn == input.SignedOn && existing.EvidenceReference == input.EvidenceReference &&
                protection.Matches(community, input.RequestId, existing.ProtectedIban, input.Iban);
            return same ? Outcome<SepaMandateView>.Success(View(existing)) : Outcome<SepaMandateView>.Fail(Failure.Conflict);
        }

        if (input.SignedOn > DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, TimeZoneInfo.FindSystemTimeZoneById(zone)).DateTime))
            return Outcome<SepaMandateView>.Invalid("signedOn", "sepa.mandate.signedOn.invalid");

        if (await Authorized(community, actor).AnyAsync(row =>
            row.CreditorIdentifier == input.CreditorIdentifier && row.Reference == input.Reference, ct))
            return Outcome<SepaMandateView>.Fail(Failure.Conflict);

        if (!await Context.People.AnyAsync(person => person.CommunityId == community && person.Id == input.PersonId &&
            !person.IsArchived && Context.CanAdminister(community, actor), ct))
            return Outcome<SepaMandateView>.Fail(Failure.NotFound);

        var encrypted = protection.Protect(community, input.RequestId, input.Iban);
        var ending = input.Iban[^4..];
        var inserted = await Context.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "SepaMandates" ("CommunityId", "Id", "PersonId", "CreditorIdentifier", "Reference",
                "SignedOn", "ProtectedIban", "IbanEnding", "EvidenceReference", "CreatedBy", "CreatedAt")
            SELECT {community}, {input.RequestId}, {input.PersonId}, {input.CreditorIdentifier}, {input.Reference},
                {input.SignedOn}, {encrypted}, {ending}, {input.EvidenceReference}, {actor}, {now}
            WHERE comunitapp_can_administer({community}, {actor}) AND EXISTS (
                SELECT 1 FROM "People" WHERE "CommunityId" = {community} AND "Id" = {input.PersonId} AND NOT "IsArchived"
            )
            """, ct);
        if (inserted == 0) return Outcome<SepaMandateView>.Fail(Failure.NotFound);
        var saved = await Authorized(community, actor).SingleOrDefaultAsync(row => row.Id == input.RequestId, ct);
        if (saved is null) return Outcome<SepaMandateView>.Fail(Failure.NotFound);

        await tx.CommitAsync(ct);
        return Outcome<SepaMandateView>.Success(View(saved));
    }

    public async Task<Outcome<SepaMandateView>> RevokeAsync(
        Guid community, Guid actor, Guid id, string reason, DateTimeOffset now, CancellationToken ct)
    {
        await using var tx = await Context.Database.BeginTransactionAsync(ct);
        await FinancialPersistence.LockAsync(Context, community, ct);
        var query = Authorized(community, actor).Where(row => row.Id == id);
        await query.Where(row => row.RevokedAt == null).ExecuteUpdateAsync(setters => setters
            .SetProperty(row => row.RevokedBy, actor)
            .SetProperty(row => row.RevokedAt, now)
            .SetProperty(row => row.RevocationReason, reason), ct);
        var mandate = await query.SingleOrDefaultAsync(ct);
        if (mandate is null) return Outcome<SepaMandateView>.Fail(Failure.NotFound);
        if (mandate.RevokedBy != actor || mandate.RevocationReason != reason)
            return Outcome<SepaMandateView>.Fail(Failure.Conflict);

        await tx.CommitAsync(ct);
        return Outcome<SepaMandateView>.Success(View(mandate));
    }

    private static SepaMandateView View(SepaMandate row) =>
        new(row.Id, row.PersonId, row.CreditorIdentifier, row.Reference, row.SignedOn, "•••• " + row.IbanEnding,
            row.EvidenceReference, row.CreatedBy, row.CreatedAt, row.RevokedBy, row.RevokedAt, row.RevocationReason);
}
