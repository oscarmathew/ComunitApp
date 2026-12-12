using System.Text.Json;
using ComunitApp.Application.Assessments;
using ComunitApp.Application.Common;
using ComunitApp.Domain.Communities;
using ComunitApp.Domain.Assessments;
using Microsoft.EntityFrameworkCore;

namespace ComunitApp.Infrastructure.Services;

public sealed class AssessmentAgreementRepository(CommunityDbContext db) : BaseRepository<Community>(db), IAssessmentAgreementRepository
{
    public Task<List<AgreementSummary>> ListAsync(Guid community, Guid actor, PageQuery page, CancellationToken ct) =>
        Context.Database.SqlQuery<AgreementSummary>($"""
            SELECT id AS "Id", meeting_date AS "MeetingDate", reference AS "Reference", concept AS "Concept", amount::text AS "Amount"
            FROM assessment_agreements WHERE community={community} AND comunitapp_can_administer({community},{actor})
            ORDER BY meeting_date DESC,id LIMIT {page.Limit} OFFSET {page.Offset}
            """).ToListAsync(ct);

    private sealed record Stored(Guid Id, DateOnly MeetingDate, string Reference, string Concept, string Amount, Guid RuleId, string Snapshot, Guid Actor, DateTimeOffset RecordedAt, bool Generated);
    public async Task<AssessmentAgreement?> FindAsync(Guid community, Guid id, Guid actor, CancellationToken ct)
    {
        var row = await Context.Database.SqlQuery<Stored>($"""
            SELECT id AS "Id", meeting_date AS "MeetingDate", reference AS "Reference", concept AS "Concept", amount::text AS "Amount",
            rule AS "RuleId", snapshot::text AS "Snapshot", actor AS "Actor", recorded_at AS "RecordedAt",
            EXISTS(SELECT 1 FROM assessment_plans WHERE community={community} AND agreement={id}) AS "Generated"
            FROM assessment_agreements WHERE community={community} AND id={id} AND comunitapp_can_administer({community},{actor})
            """).SingleOrDefaultAsync(ct);
        return row is null ? null : new(new(row.Id, row.MeetingDate, row.Reference, row.Concept, row.Amount), row.RuleId,
            JsonSerializer.Deserialize<AssessmentPreview>(row.Snapshot)!, row.Actor, row.RecordedAt, row.Generated);
    }

    public Task<List<PropertyInstallment>> InstallmentsAsync(Guid community, Guid agreement, int number, Guid actor, CancellationToken ct) =>
        Context.Database.SqlQuery<PropertyInstallment>($"""
            SELECT d.property AS "PropertyId", d.property_name AS "PropertyName", d.due_date AS "DueDate", d.amount::text AS "Amount",
                issued.id AS "ReceiptId", latest.payer_name AS "PayerName", balance.remaining::text AS "Remaining"
            FROM assessment_property_installments d LEFT JOIN assessment_receipts issued
                ON issued.community=d.community AND issued.property=d.property AND issued.agreement=d.agreement AND issued.installment_number=d.number
            LEFT JOIN receipt_balances balance ON balance.community=issued.community AND balance.property=issued.property
                AND balance.id=issued.id AND balance.kind='Assessment'
            LEFT JOIN LATERAL (SELECT r.payer_name FROM assessment_receipts r WHERE r.community=issued.community
                AND r.property=issued.property AND r.id=issued.id ORDER BY r.version DESC LIMIT 1) latest ON true
            WHERE d.community={community} AND d.agreement={agreement} AND d.number={number}
                AND comunitapp_can_administer({community},{actor}) ORDER BY d.property_name,d.property
            """).ToListAsync(ct);

    public async Task<Outcome<bool>> StoreInstallmentsAsync(Guid community, Guid agreement, Guid actor,
        IEnumerable<InstallmentAllocation> schedule, CancellationToken ct)
    {
        await using var tx = await Context.Database.BeginTransactionAsync(ct);
        var added = await Context.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO assessment_plans(community,agreement,actor)
            SELECT community,id,{actor} FROM assessment_agreements WHERE community={community} AND id={agreement}
                AND comunitapp_can_administer({community},{actor}) ON CONFLICT DO NOTHING
            """, ct);
        if (added == 0)
        {
            var existing = await FindAsync(community, agreement, actor, ct);
            return existing?.InstallmentsGenerated == true ? Outcome<bool>.Success(true) : Outcome<bool>.Fail(Failure.NotFound);
        }
        foreach (var installment in schedule)
        {
            ct.ThrowIfCancellationRequested();
            var ids = installment.Shares.Select(row => row.PropertyId).ToArray();
            var names = installment.Shares.Select(row => row.PropertyName).ToArray();
            var amounts = installment.Shares.Select(row => row.Amount).ToArray();
            var inserted = await Context.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO assessment_property_installments(community,agreement,number,property,property_name,due_date,amount)
                SELECT {community},{agreement},{installment.Number},p.id,p.name,{installment.DueDate},p.amount
                FROM unnest({ids},{names},{amounts}) AS p(id,name,amount) WHERE comunitapp_can_administer({community},{actor})
                """, ct);
            if (inserted != ids.Length) return Outcome<bool>.Fail(Failure.NotFound);
        }
        await tx.CommitAsync(ct);
        return Outcome<bool>.Success(true);
    }

    public async Task<Outcome<Guid>> InsertAsync(Guid community, AssessmentAgreement agreement, CancellationToken ct)
    {
        var s = agreement.Summary;
        var inserted = await Context.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO assessment_agreements(community,id,rule,meeting_date,reference,concept,amount,snapshot,actor,recorded_at)
            SELECT {community},{s.Id},{agreement.RuleId},{s.MeetingDate},{s.Reference},{s.Concept},CAST({s.Amount} AS numeric),
                CAST({JsonSerializer.Serialize(agreement.Snapshot)} AS jsonb),{agreement.Actor},{agreement.RecordedAt}
            WHERE comunitapp_can_administer({community},{agreement.Actor})
            ON CONFLICT (community,id) DO NOTHING
            """, ct);
        if (inserted == 1) return Outcome<Guid>.Success(s.Id);
        var existing = await FindAsync(community, s.Id, agreement.Actor, ct);
        if (existing is null) return Outcome<Guid>.Fail(Failure.NotFound);
        return existing.Summary == s && existing.RuleId == agreement.RuleId && existing.Snapshot.Fingerprint == agreement.Snapshot.Fingerprint
            ? Outcome<Guid>.Success(s.Id) : Outcome<Guid>.Fail(Failure.Conflict);
    }
}
