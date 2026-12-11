using System.Text.Json;
using ComunitApp.Application.Assessments;
using ComunitApp.Application.Common;
using ComunitApp.Domain.Communities;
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

    private sealed record Stored(Guid Id, DateOnly MeetingDate, string Reference, string Concept, string Amount, Guid RuleId, string Snapshot, Guid Actor, DateTimeOffset RecordedAt);
    public async Task<AssessmentAgreement?> FindAsync(Guid community, Guid id, Guid actor, CancellationToken ct)
    {
        var row = await Context.Database.SqlQuery<Stored>($"""
            SELECT id AS "Id", meeting_date AS "MeetingDate", reference AS "Reference", concept AS "Concept", amount::text AS "Amount",
            rule AS "RuleId", snapshot::text AS "Snapshot", actor AS "Actor", recorded_at AS "RecordedAt"
            FROM assessment_agreements WHERE community={community} AND id={id} AND comunitapp_can_administer({community},{actor})
            """).SingleOrDefaultAsync(ct);
        return row is null ? null : new(new(row.Id, row.MeetingDate, row.Reference, row.Concept, row.Amount), row.RuleId,
            JsonSerializer.Deserialize<AssessmentPreview>(row.Snapshot)!, row.Actor, row.RecordedAt);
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
