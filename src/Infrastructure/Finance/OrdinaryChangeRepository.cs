using System.Data;
using ComunitApp.Application.Assessments;
using ComunitApp.Application.Common;
using ComunitApp.Application.Finance;
using ComunitApp.Domain.Assessments;
using ComunitApp.Domain.Communities;
using ComunitApp.Domain.Expenses;
using ComunitApp.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;

namespace ComunitApp.Infrastructure.Finance;

public sealed class OrdinaryChangeRepository(CommunityDbContext db, IReceiptRepository payers)
    : BaseRepository<Community>(db), IOrdinaryChangeRepository
{
    private sealed record State(Guid Property, int Version, bool Cancelled, bool Blocked, Guid OwnershipId,
        string PayerName, DateOnly DueDate, decimal Amount, string PropertyName);

    private Task<State?> StateAsync(Guid community, Guid id, Guid actor, CancellationToken ct) =>
        Context.Database.SqlQuery<State>($"""
            SELECT r.property AS "Property", r.version AS "Version", r.cancelled AS "Cancelled",
              r.ownership AS "OwnershipId", r.payer_name AS "PayerName", d.due_date AS "DueDate",
              d.amount AS "Amount", d.property_name AS "PropertyName",
              (EXISTS (SELECT 1 FROM active_payments p WHERE p.community=r.community AND p.ordinary=r.id)
               OR EXISTS (SELECT 1 FROM current_returns t JOIN payment_allocations p
                  ON p.community=t.community AND p.id=t.allocation
                  WHERE p.community=r.community AND p.ordinary=r.id)) AS "Blocked"
            FROM ordinary_receipt_state r JOIN original_issued_receipts d
              ON d.community=r.community AND d.property=r.property AND d.id=r.id AND d.kind='Ordinary'
            WHERE r.community={community} AND r.id={id} AND comunitapp_can_administer(r.community,{actor})
            """).SingleOrDefaultAsync(ct);

    public async Task<OrdinaryReview?> ReadAsync(Guid community, Guid id, Guid actor, CancellationToken ct)
    {
        await using var tx = await Context.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var state = await StateAsync(community, id, actor, ct);
        if (state is null) return null;
        var history = await Context.Database.SqlQuery<OrdinaryRevision>($"""
            SELECT 1 AS "Version",'Issue' AS "Action", d.payer_name AS "PayerName", NULL::text AS "Reason",
                r.actor AS "Actor", r.issued_at AS "RecordedAt"
            FROM ordinary_receipts r JOIN monthly_dues_properties d USING(community,batch,property)
            WHERE r.community={community} AND r.id={id} AND comunitapp_can_administer(r.community,{actor})
            UNION ALL
            SELECT version,action,payer_name,reason,actor,recorded_at FROM ordinary_receipt_changes
            WHERE community={community} AND receipt={id} AND comunitapp_can_administer(community,{actor})
            ORDER BY "Version" DESC
            """).ToListAsync(ct);
        List<OwnershipPeriod> options = state.Blocked ? [] :
            await payers.OptionsAsync(community, state.Property, actor, state.DueDate, ct) ?? [];
        await tx.CommitAsync(ct);
        return new(state.Version, state.Cancelled, state.Blocked, state.OwnershipId, state.PayerName, state.DueDate,
            EuroMoney.Text(state.Amount), state.PropertyName,
            options.Select(o => new OrdinaryPayerOption(o.Id, o.Name, o.From, o.To)).ToList(), history);
    }

    public async Task<Outcome<int>> ChangeAsync(Guid community, Guid id, Guid actor, OrdinaryChangeInput input, CancellationToken ct)
    {
        await using var tx = await Context.Database.BeginTransactionAsync(ct);
        await FinancialPersistence.LockAsync(Context, community, ct);
        var state = await StateAsync(community, id, actor, ct);
        if (state is null) return Outcome<int>.Fail(Failure.NotFound);
        var version = input.Version + 1;
        var replay = await Context.Database.SqlQuery<bool?>($"""
            SELECT receipt={id} AND actor={actor} AND version={version} AND reason={input.Reason} AND action={input.Action}
                AND (action='Cancel' OR ownership={input.OwnershipId ?? Guid.Empty}) AS "Value"
            FROM ordinary_receipt_changes WHERE community={community} AND request_id={input.RequestId}
            """).SingleOrDefaultAsync(ct);
        if (replay.HasValue) return replay.Value ? Outcome<int>.Success(version) : Outcome<int>.Fail(Failure.Conflict);
        if (state.Blocked || state.Version != input.Version || state.Cancelled != (input.Action == "Reissue") ||
            (input.Action == "Correct" && input.OwnershipId == state.OwnershipId))
            return Outcome<int>.Fail(Failure.Conflict);

        var owner = state.OwnershipId;
        var name = state.PayerName;
        if (input.Action != "Cancel")
        {
            var options = await payers.OptionsAsync(community, state.Property, actor, state.DueDate, ct);
            var choice = options?.SingleOrDefault(x => x.Id == input.OwnershipId);
            if (choice is null) return Outcome<int>.Invalid("ownershipId", "receipt.payer.invalid");
            owner = choice.Id;
            name = choice.Name;
        }
        var written = await Context.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO ordinary_receipt_changes(community,property,receipt,version,request_id,action,ownership,payer_name,reason,actor)
            SELECT {community},{state.Property},{id},{version},{input.RequestId},{input.Action},{owner},{name},{input.Reason},{actor}
            WHERE comunitapp_can_administer({community},{actor})
            ON CONFLICT DO NOTHING
            """, ct);
        if (written != 1) return Outcome<int>.Fail(Failure.Conflict);
        await tx.CommitAsync(ct);
        return Outcome<int>.Success(version);
    }
}
