using System.Security.Cryptography;
using System.Text.Json;
using ComunitApp.Application.Collections;
using ComunitApp.Application.Common;
using ComunitApp.Domain.Banking;
using ComunitApp.Domain.Expenses;
using ComunitApp.Infrastructure.Finance;
using ComunitApp.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ComunitApp.Infrastructure.Collections;

public sealed partial class SepaBatchRepository(CommunityDbContext db, TimeProvider clock) : ISepaBatchRepository
{
    private sealed record Request(Guid Id, byte[] Hash);
    private sealed record State(string Value, int Version, string? Reason, Guid Actor);
    private sealed record Header(Guid Id, string State, int Version, int ProfileVersion, string CreditorName,
        string CreditorIdentifier, string BankAccountName, string IbanEnding, DateOnly From, DateOnly To,
        DateOnly CollectionDate, Guid CreatedBy, DateTimeOffset CreatedAt, string? CancellationReason,
        DateTimeOffset? CancelledAt, string TimeZoneId, bool ProfileChanged, string? Sha256);
    private sealed record Line(Guid LineId, decimal? Remaining, Guid Id, Guid Property, string Kind, string PropertyName, int Version,
        string PayerName, string MandateReference, string IbanEnding, decimal Amount, bool Released, bool Changed, DateOnly? DueDate, string? Reference, decimal? Issued, string? Concept,
        bool AccountMismatch, string? HolderName, int? HolderVersion, bool InFile, int? FileHolderVersion,
        string? FileDebtorName, string? FileDebtorSource, bool DebtorReconstructed);
    private sealed record Summary(Guid Id, string State, int Version, DateOnly From, DateOnly To,
        DateOnly CollectionDate, int ItemCount, string Total, DateTimeOffset CreatedAt, string? ClosureStatus);

    // Permission changes hold the community access lock, so taking it before the financial lock lets a
    // pending revocation finish first, or makes it wait until this write commits. Nothing takes them in reverse.
    private async Task LockAsync(Guid community, CancellationToken ct)
    {
        await CommunityUserRepository.LockAsync(db, community, ct);
        await FinancialPersistence.LockAsync(db, community, ct);
    }

    public async Task<Outcome<SepaBatchDetail>> SaveAsync(
        Guid community, Guid actor, SepaBatchInput input, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await LockAsync(community, ct);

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

        // Disposing the transaction without committing rolls back every insert above.
        var saved = await DetailAsync(community, actor, batch, ct);
        if (saved.Error is null) await tx.CommitAsync(ct);
        return saved;
    }

    public async Task<Outcome<IReadOnlyList<SepaBatchSummary>>> ListAsync(Guid community, Guid actor, CancellationToken ct)
    {
        var rows = await db.Database.SqlQuery<Summary>($"""
            SELECT b.id AS "Id", s.state AS "State", s.version AS "Version", b.period_from AS "From",
                b.period_to AS "To", b.collection_date AS "CollectionDate", t.count AS "ItemCount",
                t.total AS "Total", b.created_at AS "CreatedAt", cr.status AS "ClosureStatus"
            FROM sepa_batches b
            JOIN sepa_batch_states s ON s.community=b.community AND s.batch=b.id
            LEFT JOIN sepa_closure_reviews cr ON cr.community=b.community AND cr.batch=b.id
            CROSS JOIN LATERAL (
                SELECT count(*)::int AS count, COALESCE(sum(l.amount),0)::numeric(1000,2)::text AS total FROM sepa_batch_lines l
                WHERE l.community=b.community AND l.batch=b.id
            ) t
            WHERE b.community={community} AND comunitapp_can_administer(b.community,{actor})
            ORDER BY b.created_at DESC, b.id
            """).ToListAsync(ct);
        return Outcome<IReadOnlyList<SepaBatchSummary>>.Success(rows.Select(r => new SepaBatchSummary(r.Id, r.State,
            r.Version, r.From, r.To, r.CollectionDate, r.ItemCount, r.Total, r.CreatedAt, r.ClosureStatus)).ToArray());
    }

    public async Task<Outcome<SepaBatchDetail>> ReadAsync(Guid community, Guid actor, Guid batch, CancellationToken ct)
    {
        if (db.Database.CurrentTransaction is not null) return await DetailAsync(community, actor, batch, ct);
        // Keep reservations, balances and reconciliation history on the same snapshot.
        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead, ct);
        return await DetailAsync(community, actor, batch, ct);
    }

    private sealed record Review(string Status, string Revision, bool Resolved);

    private async Task<SepaClosureReview> ClosureAsync(Guid community, Guid batch, CancellationToken ct)
    {
        var review = await db.Database.SqlQuery<Review>($"""
            SELECT status AS "Status", revision AS "Revision", resolved AS "Resolved"
            FROM sepa_closure_reviews WHERE community={community} AND batch={batch}
            """).SingleAsync(ct);
        var history = await db.Database.SqlQuery<SepaClosure>($"""
            SELECT revision AS "Revision", actor AS "Actor", recorded_at AS "RecordedAt"
            FROM sepa_closures WHERE community={community} AND batch={batch} ORDER BY recorded_at,revision
            """).ToListAsync(ct);
        return new(review.Status, review.Revision, review.Resolved && review.Status != "Closed", history);
    }

    public async Task<Outcome<SepaBatchDetail>> CloseAsync(Guid community, Guid actor, Guid batch,
        SepaCloseInput input, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await LockAsync(community, ct);
        var current = await DetailAsync(community, actor, batch, ct);
        if (current.Value is not { } detail) return current;
        if (!input.Confirmed || detail.Closure is not { } review || input.Revision != review.Revision)
            return Outcome<SepaBatchDetail>.Fail(Failure.Conflict);
        if (review.Status == "Closed" && review.History.Any(c => c.Revision == input.Revision && c.Actor == actor))
            return current;
        if (!review.CanClose) return Outcome<SepaBatchDetail>.Fail(Failure.Conflict);
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO sepa_closures(community,batch,revision,actor)
            VALUES ({community},{batch},{input.Revision},{actor})
            """, ct);
        var saved = await DetailAsync(community, actor, batch, ct);
        if (saved.Value?.Closure?.Status != "Closed") return Outcome<SepaBatchDetail>.Fail(Failure.Conflict);
        await tx.CommitAsync(ct);
        return saved;
    }

    public async Task<Outcome<SepaBatchDetail>> RecordBankEventAsync(
        Guid community, Guid actor, Guid batch, SepaBankInput input, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await LockAsync(community, ct);
        var review = await DetailAsync(community, actor, batch, ct);
        if (review.Value is not { } detail) return review;
        var last = detail.BankEvents?.LastOrDefault();
        if (last is not null && last.Version - 1 == input.Version && last.Actor == actor &&
            last.State == input.State && last.BankDate == input.BankDate &&
            last.Reference == input.Reference && last.Evidence == input.Evidence) return review;

        var allowed = detail.State switch
        {
            "Downloaded" => input.State is "Uploaded" or "PendingApproval" or "Submitted",
            "Uploaded" => input.State is "PendingApproval" or "Submitted",
            "PendingApproval" => input.State == "Submitted",
            _ => false
        };
        if (!allowed || detail.Version != input.Version)
            return Outcome<SepaBatchDetail>.Fail(Failure.Conflict);

        // Record external facts even if mandates or the current profile have since changed.
        var zoneId = await db.Communities.Where(c => c.Id == community).Select(c => c.TimeZoneId).SingleAsync(ct);
        var zone = TimeZoneInfo.FindSystemTimeZoneById(zoneId);
        var generated = await db.Database.SqlQuery<DateTimeOffset>($"""
            SELECT verified_at AS "Value" FROM sepa_files WHERE community={community} AND batch={batch}
            """).SingleAsync(ct);
        var earliest = last?.BankDate ?? DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(generated, zone).DateTime);
        if (input.BankDate < earliest || input.BankDate > DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), zone).DateTime))
            return Outcome<SepaBatchDetail>.Invalid("bankDate", "sepa.bankDate.invalid");

        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO sepa_batch_events (community,batch,version,kind,actor,bank_date,bank_reference,evidence_reference)
            VALUES ({community},{batch},{input.Version + 1},{input.State},{actor},{input.BankDate},{input.Reference},{input.Evidence})
            """, ct);
        var saved = await DetailAsync(community, actor, batch, ct);
        if (saved.Error is null) await tx.CommitAsync(ct);
        return saved;
    }

    public async Task<Outcome<SepaBatchDetail>> CancelAsync(
        Guid community, Guid actor, Guid batch, int version, string reason, CancellationToken ct, bool confirmedNotUploaded = false)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await LockAsync(community, ct);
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
        if (state.Version != version || (state.Value != "Draft" &&
            !(confirmedNotUploaded && state.Value is "Generated" or "Downloaded")))
            return Outcome<SepaBatchDetail>.Fail(Failure.Conflict);

        // Generated files require an explicit confirmation that no copy has been uploaded.
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO sepa_batch_events (community,batch,version,kind,reason,actor,confirmed_not_uploaded)
            VALUES ({community},{batch},{version + 1},'Cancelled',{reason},{actor},{state.Value != "Draft"})
            """, ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE sepa_batch_lines SET released_at=clock_timestamp()
            WHERE community={community} AND batch={batch} AND released_at IS NULL
            """, ct);
        var cancelled = await DetailAsync(community, actor, batch, ct);
        if (cancelled.Error is null) await tx.CommitAsync(ct);
        return cancelled;
    }

    private async Task<Outcome<SepaBatchDetail>> DetailAsync(Guid community, Guid actor, Guid batch, CancellationToken ct)
    {
        var header = await db.Database.SqlQuery<Header>($"""
            SELECT b.id AS "Id", s.state AS "State", s.version AS "Version", b.profile_version AS "ProfileVersion",
                p."CreditorName", p."CreditorIdentifier", a."Name" AS "BankAccountName", p."IbanEnding",
                b.period_from AS "From", b.period_to AS "To", b.collection_date AS "CollectionDate",
                b.actor AS "CreatedBy", b.created_at AS "CreatedAt",
                c.reason AS "CancellationReason", c.recorded_at AS "CancelledAt", co."TimeZoneId",
                encode(f.sha256,'hex') AS "Sha256",
                s.state<>'Cancelled' AND b.profile_version<>(SELECT max(v."Version") FROM "SepaCreditorProfiles" v
                    WHERE v."CommunityId"=b.community) AS "ProfileChanged"
            FROM sepa_batches b
            LEFT JOIN sepa_files f ON f.community=b.community AND f.batch=b.id
            JOIN "Communities" co ON co."Id"=b.community
            JOIN sepa_batch_states s ON s.community=b.community AND s.batch=b.id
            JOIN "SepaCreditorProfiles" p ON p."CommunityId"=b.community AND p."Version"=b.profile_version
            JOIN "BankAccounts" a ON a."CommunityId"=p."CommunityId" AND a."Id"=p."BankAccountId"
            LEFT JOIN sepa_batch_events c ON c.community=b.community AND c.batch=b.id AND c.kind='Cancelled'
            WHERE b.community={community} AND b.id={batch} AND comunitapp_can_administer(b.community,{actor})
            """).SingleOrDefaultAsync(ct);
        if (header is null) return Outcome<SepaBatchDetail>.Fail(Failure.NotFound);
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(),
            TimeZoneInfo.FindSystemTimeZoneById(header.TimeZoneId)).DateTime);

        // A reserved line is flagged when its receipt no longer matches the review, with the same rules as the
        // candidates: a payment, a new version, a cancellation, a revoked or no longer unique mandate, or a
        // return awaiting review (even once the balance is back to the reserved amount).
        var lines = await db.Database.SqlQuery<Line>($"""
            SELECT l.id AS "LineId", r.remaining AS "Remaining", COALESCE(l.ordinary,l.assessment) AS "Id", l.property AS "Property",
                CASE WHEN l.ordinary IS NULL THEN 'Assessment' ELSE 'Ordinary' END AS "Kind",
                pr."Name" AS "PropertyName", l.receipt_version AS "Version", l.payer_name AS "PayerName",
                m."Reference" AS "MandateReference", m."IbanEnding", l.amount AS "Amount",
                r.due_date AS "DueDate", r.reference AS "Reference", r.amount AS "Issued", fc.concept AS "Concept",
                l.released_at IS NOT NULL AS "Released",
                l.released_at IS NULL AND (r.id IS NULL OR r.version<>l.receipt_version
                    OR (r.remaining<>l.amount AND NOT (r.remaining=0 AND EXISTS (
                        SELECT FROM sepa_order_latest e JOIN active_payments p
                        ON p.community=e.community AND p.id=e.allocation
                        WHERE e.community=l.community AND e.line=l.id AND e.kind='Matched'
                          AND NOT EXISTS (SELECT FROM current_returns t WHERE t.community=p.community AND t.allocation=p.id)
                    )))
                    OR m."RevokedAt" IS NOT NULL OR active.count<>1 OR active.id<>l.mandate OR returned.pending
                    OR (r.account IS NOT NULL AND r.account<>bp."BankAccountId")) AS "Changed",
                l.released_at IS NULL AND (r.account IS NOT NULL AND r.account<>bp."BankAccountId") AS "AccountMismatch",
                holder.name AS "HolderName", holder.version AS "HolderVersion", fd.line IS NOT NULL AS "InFile",
                fd.holder_version AS "FileHolderVersion", fd.debtor_name AS "FileDebtorName",
                coalesce(fh.name, l.payer_name) AS "FileDebtorSource", coalesce(fd.reconstructed,false) AS "DebtorReconstructed"
            FROM sepa_batch_lines l
            JOIN sepa_batches b ON b.community=l.community AND b.id=l.batch
            JOIN "SepaCreditorProfiles" bp ON bp."CommunityId"=b.community AND bp."Version"=b.profile_version
            LEFT JOIN sepa_file_concepts fc ON fc.community=l.community AND fc.batch=l.batch AND fc.line=l.id
            JOIN "Properties" pr ON pr."CommunityId"=l.community AND pr."Id"=l.property
            JOIN "SepaMandates" m ON m."CommunityId"=l.community AND m."Id"=l.mandate
            LEFT JOIN sepa_mandate_current_holders holder ON holder.community=l.community AND holder.mandate=l.mandate
            LEFT JOIN sepa_file_debtors fd ON fd.community=l.community AND fd.batch=l.batch AND fd.line=l.id
            LEFT JOIN sepa_mandate_holders fh ON fh.community=fd.community AND fh.mandate=fd.mandate
                AND fh.version=fd.holder_version
            LEFT JOIN receipt_balances r ON r.community=l.community AND r.property=l.property
                AND r.id=COALESCE(l.ordinary,l.assessment)
                AND r.kind=CASE WHEN l.ordinary IS NULL THEN 'Assessment' ELSE 'Ordinary' END
            LEFT JOIN ordinary_receipt_state o ON l.ordinary IS NOT NULL
                AND o.community=l.community AND o.property=l.property AND o.id=l.ordinary
            LEFT JOIN assessment_receipts a ON l.assessment IS NOT NULL
                AND a.community=l.community AND a.property=l.property AND a.id=l.assessment AND a.version=r.version
            LEFT JOIN "Ownerships" owner ON owner."CommunityId"=l.community AND owner."PropertyId"=l.property
                AND owner."Id"=COALESCE(o.ownership,a.ownership)
            CROSS JOIN LATERAL (
                SELECT count(*)::int AS count, (array_agg(x."Id"))[1] AS id FROM (
                    SELECT "Id" FROM "SepaMandates"
                    WHERE "CommunityId"=l.community AND "PersonId"=owner."PersonId"
                        AND "CreditorIdentifier"=m."CreditorIdentifier" AND "RevokedAt" IS NULL AND "SignedOn"<={today}
                    LIMIT 2
                ) x
            ) active
            CROSS JOIN LATERAL (
                SELECT EXISTS (
                    SELECT 1 FROM current_returns t
                    JOIN payment_allocations p ON p.community=t.community AND p.id=t.allocation
                    WHERE p.community=l.community AND p.property=l.property
                        AND COALESCE(p.ordinary,p.assessment)=COALESCE(l.ordinary,l.assessment)
                        AND (p.ordinary IS NOT NULL)=(l.ordinary IS NOT NULL)
                        AND NOT EXISTS (SELECT 1 FROM return_recollections c
                            WHERE c.community=t.community AND c.bank_return=t.id)
                ) AS pending
            ) returned
            WHERE l.community={community} AND l.batch={batch}
            ORDER BY pr."Name", l.property, "Kind", "Id"
            """).ToListAsync(ct);

        IReadOnlyList<SepaBankEvent> history = [];
        if (header.State is "Uploaded" or "PendingApproval" or "Submitted")
            history = await db.Database.SqlQuery<SepaBankEvent>($"""
                SELECT version AS "Version", kind AS "State", bank_date AS "BankDate",
                    bank_reference AS "Reference", evidence_reference AS "Evidence", actor AS "Actor", recorded_at AS "RecordedAt"
                FROM sepa_batch_events WHERE community={community} AND batch={batch}
                    AND bank_date IS NOT NULL AND version<={header.Version} ORDER BY version
                """).ToListAsync(ct);

        // Lines saved before the per-order limit was enforced cannot be written to the file.
        bool TooLarge(Line l) => !l.Released && l.Amount > SepaCoreFileGenerator.MaximumDebit;
        // Lines in a file report the debtor written to its XML, whatever the mandate holder is now. Files
        // older than the snapshot are reconstructed from the holder history (or the payer name used then);
        // without a recorded holder version they stay blocked until the batch is cancelled and saved again.
        string? Debtor(Line l) => l.InFile
            ? l.FileDebtorName ?? SpanishSepaData.NormalizeText(l.FileDebtorSource, SpanishSepaData.PartyNameLength)
            : SpanishSepaData.NormalizeText(l.HolderName, SpanishSepaData.PartyNameLength);
        int? Holder(Line l) => l.InFile ? l.FileHolderVersion : l.HolderVersion;
        var orders = history.Count == 0 ? null : await OrdersAsync(community, batch, lines, ct);
        return Outcome<SepaBatchDetail>.Success(new(header.Id, header.State, header.Version, header.ProfileVersion,
            header.CreditorName, header.CreditorIdentifier, header.BankAccountName, "•••• " + header.IbanEnding,
            header.From, header.To, header.CollectionDate, lines.Count, EuroMoney.Total(lines.Select(l => l.Amount)),
            header.CreatedBy, header.CreatedAt, header.CancellationReason, header.CancelledAt,
            lines.Select(l => new SepaBatchLine(l.Id, l.Property, l.Kind, l.PropertyName, l.Version, l.PayerName,
                l.MandateReference, "•••• " + l.IbanEnding, EuroMoney.Text(l.Amount), l.Released, l.Changed || TooLarge(l),
                l.Concept ?? SepaConcept.Build(l.DueDate, l.Reference, l.PropertyName, l.Amount < l.Issued),
                orders?[l.LineId], Debtor(l),
                l.AccountMismatch ? "account" : TooLarge(l) ? "amount" : !l.Released && Holder(l) is null ? "holder" : null,
                Holder(l), l.DebtorReconstructed)).ToArray(),
            header.ProfileChanged, header.Sha256, history, orders is null ? null : await ClosureAsync(community, batch, ct)));
    }
}
