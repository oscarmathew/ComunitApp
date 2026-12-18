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
    private sealed record Holder(Guid Mandate, int Version, string Name);
    private sealed record Change(Guid Mandate, string Name, string Evidence, string? Reason, Guid Actor);

    private IQueryable<SepaMandate> Authorized(Guid community, Guid actor) =>
        ReadOnlyQuery.Where(row => row.CommunityId == community && Context.CanAdminister(community, actor));

    private async Task<Dictionary<Guid, Holder>> CurrentHoldersAsync(Guid community, Guid[] mandates, CancellationToken ct) =>
        (await Context.Database.SqlQuery<Holder>($"""
            SELECT mandate AS "Mandate", version AS "Version", name AS "Name" FROM sepa_mandate_current_holders
            WHERE community={community} AND mandate = ANY({mandates})
            """).ToListAsync(ct)).ToDictionary(h => h.Mandate);

    private async Task<SepaMandateView> ViewAsync(Guid community, SepaMandate row, CancellationToken ct) =>
        View(row, (await CurrentHoldersAsync(community, [row.Id], ct)).GetValueOrDefault(row.Id));

    public async Task<IReadOnlyList<SepaMandateView>> ListAsync(
        Guid community, Guid actor, Guid person, PageQuery page, CancellationToken ct)
    {
        var rows = await Authorized(community, actor).Where(row => row.PersonId == person)
            .OrderByDescending(row => row.CreatedAt).ThenBy(row => row.Id).Skip(page.Offset).Take(page.Limit)
            .ToListAsync(ct);
        var holders = await CurrentHoldersAsync(community, rows.Select(r => r.Id).ToArray(), ct);
        return rows.Select(row => View(row, holders.GetValueOrDefault(row.Id))).ToList();
    }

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
            var view = await ViewAsync(community, existing, ct);
            var same = existing.CreatedBy == actor && existing.PersonId == input.PersonId &&
                existing.CreditorIdentifier == input.CreditorIdentifier && existing.Reference == input.Reference &&
                existing.SignedOn == input.SignedOn && existing.EvidenceReference == input.EvidenceReference &&
                view.HolderVersion == 1 && view.HolderName == input.HolderName &&
                protection.Matches(community, input.RequestId, existing.ProtectedIban, input.Iban);
            return same ? Outcome<SepaMandateView>.Success(view) : Outcome<SepaMandateView>.Fail(Failure.Conflict);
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
        // The first holder version shares the mandate's request ID and documentary evidence.
        await Context.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO sepa_mandate_holders (community,mandate,version,request_id,name,evidence,actor,recorded_at)
            VALUES ({community},{input.RequestId},1,{input.RequestId},{input.HolderName},{input.EvidenceReference},{actor},{now})
            """, ct);
        var saved = await Authorized(community, actor).SingleOrDefaultAsync(row => row.Id == input.RequestId, ct);
        if (saved is null) return Outcome<SepaMandateView>.Fail(Failure.NotFound);

        var result = await ViewAsync(community, saved, ct);
        await tx.CommitAsync(ct);
        return Outcome<SepaMandateView>.Success(result);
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

        var result = await ViewAsync(community, mandate, ct);
        await tx.CommitAsync(ct);
        return Outcome<SepaMandateView>.Success(result);
    }

    public async Task<Outcome<SepaMandateView>> ChangeHolderAsync(Guid community, Guid actor, Guid id,
        ChangeSepaMandateHolder input, DateTimeOffset now, CancellationToken ct)
    {
        await using var tx = await Context.Database.BeginTransactionAsync(ct);
        await CommunityUserRepository.LockAsync(Context, community, ct);
        await FinancialPersistence.LockAsync(Context, community, ct);
        var mandate = await Authorized(community, actor).SingleOrDefaultAsync(row => row.Id == id, ct);
        if (mandate is null) return Outcome<SepaMandateView>.Fail(Failure.NotFound);

        var replay = await Context.Database.SqlQuery<Change>($"""
            SELECT mandate AS "Mandate", name AS "Name", evidence AS "Evidence", reason AS "Reason", actor AS "Actor"
            FROM sepa_mandate_holders WHERE community={community} AND request_id={input.RequestId}
            """).SingleOrDefaultAsync(ct);
        if (replay is not null)
            return replay == new Change(id, input.Name, input.EvidenceReference, input.Reason, actor)
                ? Outcome<SepaMandateView>.Success(await ViewAsync(community, mandate, ct))
                : Outcome<SepaMandateView>.Fail(Failure.Conflict);

        var current = await ViewAsync(community, mandate, ct);
        if (mandate.RevokedAt is not null || current.HolderVersion != input.Version)
            return Outcome<SepaMandateView>.Fail(Failure.Conflict);
        // A generated file not yet uploaded already carries the previous name; cancel that batch first.
        if (await Context.Database.SqlQuery<int>($"""
                SELECT 1 AS "Value" FROM sepa_batch_lines l
                JOIN sepa_batch_states s ON s.community=l.community AND s.batch=l.batch
                WHERE l.community={community} AND l.mandate={id} AND l.released_at IS NULL
                    AND s.state IN ('Generated','Downloaded')
                """).AnyAsync(ct))
            return Outcome<SepaMandateView>.Invalid("mandate", "sepa.mandate.holder.inFile");
        var inserted = await Context.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO sepa_mandate_holders (community,mandate,version,request_id,name,evidence,reason,actor,recorded_at)
            SELECT {community},{id},{input.Version + 1},{input.RequestId},{input.Name},{input.EvidenceReference},
                {input.Reason},{actor},{now}
            WHERE comunitapp_can_administer({community},{actor})
            """, ct);
        if (inserted == 0) return Outcome<SepaMandateView>.Fail(Failure.NotFound);

        var result = await ViewAsync(community, mandate, ct);
        await tx.CommitAsync(ct);
        return Outcome<SepaMandateView>.Success(result);
    }

    public async Task<Outcome<IReadOnlyList<SepaMandateHolderView>>> HoldersAsync(Guid community, Guid actor, Guid id,
        CancellationToken ct)
    {
        if (!await Authorized(community, actor).AnyAsync(row => row.Id == id, ct))
            return Outcome<IReadOnlyList<SepaMandateHolderView>>.Fail(Failure.NotFound);
        var rows = await Context.Database.SqlQuery<SepaMandateHolderView>($"""
            SELECT h.version AS "Version", h.name AS "Name", h.evidence AS "EvidenceReference", h.reason AS "Reason",
                h.actor AS "Actor", h.recorded_at AS "RecordedAt",
                (SELECT p."Name" FROM "CommunityMemberships" m
                    JOIN "People" p ON p."CommunityId"=m."CommunityId" AND p."Id"=m."PersonId"
                    WHERE m."CommunityId"=h.community AND m."UserId"=h.actor LIMIT 1) AS "ActorName"
            FROM sepa_mandate_holders h
            WHERE h.community={community} AND h.mandate={id} AND comunitapp_can_administer({community},{actor})
            ORDER BY h.version DESC
            """).ToListAsync(ct);
        return Outcome<IReadOnlyList<SepaMandateHolderView>>.Success(rows);
    }

    private static SepaMandateView View(SepaMandate row, Holder? holder) =>
        new(row.Id, row.PersonId, row.CreditorIdentifier, row.Reference, row.SignedOn, "•••• " + row.IbanEnding,
            row.EvidenceReference, row.CreatedBy, row.CreatedAt, row.RevokedBy, row.RevokedAt, row.RevocationReason,
            holder?.Name, holder?.Version ?? 0);
}
