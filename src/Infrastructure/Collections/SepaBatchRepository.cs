using System.Security.Cryptography;
using System.Text.Json;
using ComunitApp.Application.Collections;
using ComunitApp.Application.Common;
using ComunitApp.Domain.Expenses;
using ComunitApp.Infrastructure.Finance;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ComunitApp.Infrastructure.Collections;

public sealed class SepaBatchRepository(CommunityDbContext db, TimeProvider clock) : ISepaBatchRepository
{
    private sealed record Request(Guid Id, byte[] Hash);
    private sealed record State(string Value, int Version, string? Reason, Guid Actor);
    private sealed record Header(Guid Id, string State, int Version, int ProfileVersion, string CreditorName,
        string CreditorIdentifier, string BankAccountName, string IbanEnding, DateOnly From, DateOnly To,
        DateOnly CollectionDate, Guid CreatedBy, DateTimeOffset CreatedAt, string? CancellationReason,
        DateTimeOffset? CancelledAt);
    private sealed record Line(Guid Id, Guid Property, string Kind, string PropertyName, int Version,
        string PayerName, string MandateReference, string IbanEnding, decimal Amount, bool Released, bool Changed);
    private sealed record Summary(Guid Id, string State, int Version, DateOnly From, DateOnly To,
        DateOnly CollectionDate, int ItemCount, decimal Total, DateTimeOffset CreatedAt);

    public async Task<Outcome<SepaBatchDetail>> SaveAsync(
        Guid community, Guid actor, SepaBatchInput input, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await FinancialPersistence.LockAsync(db, community, ct);

        // A lost response is recovered with the same key, actor and content, even after the collection date passes.
        var hash = SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new { community, actor, input }));
        var previous = await db.Database.SqlQuery<Request>($"""
            SELECT id AS "Id", request_hash AS "Hash" FROM sepa_batches
            WHERE community={community} AND request_id={input.RequestId} AND comunitapp_can_administer(community,{actor})
            """).SingleOrDefaultAsync(ct);
        if (previous is not null)
            return previous.Hash.SequenceEqual(hash)
                ? await DetailAsync(community, actor, previous.Id, ct)
                : Outcome<SepaBatchDetail>.Fail(Failure.Conflict);

        var query = new SepaBatchQuery(input.CreditorIdentifier, input.From, input.To, input.CollectionDate);
        var read = await SepaBatchCandidates.ReadAsync(db, clock, community, actor, query, ct);
        if (read.Value is not { } candidates) return new(null, read.Error, read.ValidationErrors);

        var profile = await db.SepaCreditorProfiles.AsNoTracking().Where(p => p.CommunityId == community)
            .OrderByDescending(p => p.Version).Select(p => new { p.Version, p.CreditorIdentifier })
            .FirstOrDefaultAsync(ct);
        if (profile is null || profile.Version != input.ProfileVersion || profile.CreditorIdentifier != input.CreditorIdentifier)
            return Outcome<SepaBatchDetail>.Fail(Failure.Conflict);

        // Every reviewed row must still be ready with the same version, mandate, payer and amount.
        // Unticked receipts are simply absent; a changed row means the whole review is stale.
        var current = candidates.ToDictionary(c => (c.Kind, c.Property, c.Id));
        var lines = new List<SepaBatchCandidate>(input.Items!.Count);
        foreach (var item in input.Items!)
        {
            EuroMoney.TryParse(item.Amount, out var amount);
            if (!current.TryGetValue((item.Kind, item.Property, item.Id), out var row) || row.Blocker is not null ||
                row.Version != item.Version || row.MandateId != item.MandateId || row.Amount != amount ||
                row.PayerName != item.PayerName)
                return Outcome<SepaBatchDetail>.Fail(Failure.Conflict);
            lines.Add(row);
        }

        var batch = Guid.NewGuid();
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO sepa_batches (community,id,request_id,request_hash,profile_version,period_from,period_to,collection_date,actor)
            VALUES ({community},{batch},{input.RequestId},{hash},{input.ProfileVersion},{input.From},{input.To},
                {input.CollectionDate},{actor})
            """, ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO sepa_batch_events (community,batch,version,kind,actor) VALUES ({community},{batch},1,'Created',{actor})
            """, ct);
        var properties = lines.Select(l => l.Property).ToArray();
        var ordinaries = lines.Select(l => l.Kind == SepaBatchService.Ordinary ? l.Id : (Guid?)null).ToArray();
        var assessments = lines.Select(l => l.Kind == SepaBatchService.Assessment ? l.Id : (Guid?)null).ToArray();
        var versions = lines.Select(l => l.Version).ToArray();
        var payers = lines.Select(l => l.PayerName).ToArray();
        var mandates = lines.Select(l => l.MandateId!.Value).ToArray();
        var amounts = lines.Select(l => l.Amount).ToArray();
        try
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO sepa_batch_lines (community,id,batch,property,ordinary,assessment,receipt_version,payer_name,mandate,amount)
                SELECT {community},gen_random_uuid(),{batch},l.property,l.ordinary,l.assessment,l.version,l.payer,l.mandate,l.amount
                FROM unnest({properties},{ordinaries},{assessments},{versions},{payers},{mandates},{amounts})
                    AS l(property,ordinary,assessment,version,payer,mandate,amount)
                """, ct);
        }
        catch (PostgresException error) when (error.SqlState == PostgresErrorCodes.UniqueViolation)
        {
            // The community lock already serialises saves; this only guards against writers that skip it.
            return Outcome<SepaBatchDetail>.Fail(Failure.Conflict);
        }

        var saved = await DetailAsync(community, actor, batch, ct);
        await tx.CommitAsync(ct);
        return saved;
    }

    public async Task<Outcome<IReadOnlyList<SepaBatchSummary>>> ListAsync(Guid community, Guid actor, CancellationToken ct)
    {
        var rows = await db.Database.SqlQuery<Summary>($"""
            SELECT b.id AS "Id", s.state AS "State", s.version AS "Version", b.period_from AS "From",
                b.period_to AS "To", b.collection_date AS "CollectionDate", t.count AS "ItemCount",
                t.total AS "Total", b.created_at AS "CreatedAt"
            FROM sepa_batches b
            JOIN sepa_batch_states s ON s.community=b.community AND s.batch=b.id
            CROSS JOIN LATERAL (
                SELECT count(*)::int AS count, COALESCE(sum(l.amount),0) AS total FROM sepa_batch_lines l
                WHERE l.community=b.community AND l.batch=b.id
            ) t
            WHERE b.community={community} AND comunitapp_can_administer(b.community,{actor})
            ORDER BY b.created_at DESC, b.id
            """).ToListAsync(ct);
        return Outcome<IReadOnlyList<SepaBatchSummary>>.Success(rows.Select(r => new SepaBatchSummary(r.Id, r.State,
            r.Version, r.From, r.To, r.CollectionDate, r.ItemCount, EuroMoney.Text(r.Total), r.CreatedAt)).ToArray());
    }

    public Task<Outcome<SepaBatchDetail>> ReadAsync(Guid community, Guid actor, Guid batch, CancellationToken ct) =>
        DetailAsync(community, actor, batch, ct);

    public async Task<Outcome<SepaBatchDetail>> CancelAsync(
        Guid community, Guid actor, Guid batch, int version, string reason, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await FinancialPersistence.LockAsync(db, community, ct);
        var state = await db.Database.SqlQuery<State>($"""
            SELECT s.state AS "Value", s.version AS "Version", e.reason AS "Reason", e.actor AS "Actor"
            FROM sepa_batches b
            JOIN sepa_batch_states s ON s.community=b.community AND s.batch=b.id
            JOIN sepa_batch_events e ON e.community=s.community AND e.batch=s.batch AND e.version=s.version
            WHERE b.community={community} AND b.id={batch} AND comunitapp_can_administer(b.community,{actor})
            """).SingleOrDefaultAsync(ct);
        if (state is null) return Outcome<SepaBatchDetail>.Fail(Failure.NotFound);
        if (state is { Value: "Cancelled" } && state.Version == version + 1 && state.Reason == reason && state.Actor == actor)
            return await DetailAsync(community, actor, batch, ct);
        if (state.Value != "Draft" || state.Version != version) return Outcome<SepaBatchDetail>.Fail(Failure.Conflict);

        // A draft has no bank file yet, so cancelling it releases every reserved receipt at once.
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO sepa_batch_events (community,batch,version,kind,reason,actor)
            VALUES ({community},{batch},{version + 1},'Cancelled',{reason},{actor})
            """, ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE sepa_batch_lines SET released_at=clock_timestamp()
            WHERE community={community} AND batch={batch} AND released_at IS NULL
            """, ct);
        var cancelled = await DetailAsync(community, actor, batch, ct);
        await tx.CommitAsync(ct);
        return cancelled;
    }

    private async Task<Outcome<SepaBatchDetail>> DetailAsync(Guid community, Guid actor, Guid batch, CancellationToken ct)
    {
        var header = await db.Database.SqlQuery<Header>($"""
            SELECT b.id AS "Id", s.state AS "State", s.version AS "Version", b.profile_version AS "ProfileVersion",
                p."CreditorName", p."CreditorIdentifier", a."Name" AS "BankAccountName", p."IbanEnding",
                b.period_from AS "From", b.period_to AS "To", b.collection_date AS "CollectionDate",
                b.actor AS "CreatedBy", b.created_at AS "CreatedAt",
                c.reason AS "CancellationReason", c.recorded_at AS "CancelledAt"
            FROM sepa_batches b
            JOIN sepa_batch_states s ON s.community=b.community AND s.batch=b.id
            JOIN "SepaCreditorProfiles" p ON p."CommunityId"=b.community AND p."Version"=b.profile_version
            JOIN "BankAccounts" a ON a."CommunityId"=p."CommunityId" AND a."Id"=p."BankAccountId"
            LEFT JOIN sepa_batch_events c ON c.community=b.community AND c.batch=b.id AND c.kind='Cancelled'
            WHERE b.community={community} AND b.id={batch} AND comunitapp_can_administer(b.community,{actor})
            """).SingleOrDefaultAsync(ct);
        if (header is null) return Outcome<SepaBatchDetail>.Fail(Failure.NotFound);

        // A reserved line is flagged when its receipt no longer matches the review: a payment, a new
        // version, a cancellation or a revoked mandate all require the administrator to revise the batch.
        var lines = await db.Database.SqlQuery<Line>($"""
            SELECT COALESCE(l.ordinary,l.assessment) AS "Id", l.property AS "Property",
                CASE WHEN l.ordinary IS NULL THEN 'Assessment' ELSE 'Ordinary' END AS "Kind",
                pr."Name" AS "PropertyName", l.receipt_version AS "Version", l.payer_name AS "PayerName",
                m."Reference" AS "MandateReference", m."IbanEnding", l.amount AS "Amount",
                l.released_at IS NOT NULL AS "Released",
                l.released_at IS NULL AND (r.id IS NULL OR r.remaining<>l.amount OR r.version<>l.receipt_version
                    OR m."RevokedAt" IS NOT NULL) AS "Changed"
            FROM sepa_batch_lines l
            JOIN "Properties" pr ON pr."CommunityId"=l.community AND pr."Id"=l.property
            JOIN "SepaMandates" m ON m."CommunityId"=l.community AND m."Id"=l.mandate
            LEFT JOIN receipt_balances r ON r.community=l.community AND r.property=l.property
                AND r.id=COALESCE(l.ordinary,l.assessment)
                AND r.kind=CASE WHEN l.ordinary IS NULL THEN 'Assessment' ELSE 'Ordinary' END
            WHERE l.community={community} AND l.batch={batch}
            ORDER BY pr."Name", l.property, "Kind", "Id"
            """).ToListAsync(ct);

        return Outcome<SepaBatchDetail>.Success(new(header.Id, header.State, header.Version, header.ProfileVersion,
            header.CreditorName, header.CreditorIdentifier, header.BankAccountName, "•••• " + header.IbanEnding,
            header.From, header.To, header.CollectionDate, lines.Count, EuroMoney.Text(lines.Sum(l => l.Amount)),
            header.CreatedBy, header.CreatedAt, header.CancellationReason, header.CancelledAt,
            lines.Select(l => new SepaBatchLine(l.Id, l.Property, l.Kind, l.PropertyName, l.Version, l.PayerName,
                l.MandateReference, "•••• " + l.IbanEnding, EuroMoney.Text(l.Amount), l.Released, l.Changed)).ToArray()));
    }
}
