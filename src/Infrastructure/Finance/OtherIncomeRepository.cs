using System.Data;
using System.Security.Cryptography;
using System.Text.Json;
using ComunitApp.Application.Common;
using ComunitApp.Application.Finance;
using ComunitApp.Domain.Banking;
using ComunitApp.Domain.Expenses;
using ComunitApp.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;

namespace ComunitApp.Infrastructure.Finance;

public sealed class OtherIncomeRepository(CommunityDbContext db)
    : BaseRepository<StatementImportRow>(db), IOtherIncomeRepository
{
    private Task<StatementImportRow?> FindAsync(StatementCredit key, Guid actor, CancellationToken ct) =>
        ReadOnlyQuery.SingleOrDefaultAsync(r => r.CommunityId == key.Community && r.BatchId == key.Batch &&
            r.Id == key.Row && Context.CanAdminister(key.Community, actor), ct);

    public async Task<Outcome<OtherIncomeReview>> ReviewAsync(StatementCredit key, Guid actor, CancellationToken ct)
    {
        await using var tx = await Context.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var row = await FindAsync(key, actor, ct);
        if (row is null) return Outcome<OtherIncomeReview>.Fail(Failure.NotFound);
        if (row.PendingCredit() is not decimal amount) return Outcome<OtherIncomeReview>.Fail(Failure.Conflict);
        var state = await CreditState.ReadAsync(Context, key, actor, amount, ct);
        var history = await Context.Database.SqlQuery<OtherIncomeEntry>($"""
            SELECT c.id AS "Id",(c.amount+0.00)::text AS "Amount",c.reason AS "Reason",c.actor AS "Actor",
                c.recorded_at AS "RecordedAt",r.reason AS "Reversal",r.actor AS "ReversedBy",r.recorded_at AS "ReversedAt",
                (SELECT p."Name" FROM "CommunityMemberships" m JOIN "People" p
                    ON p."CommunityId"=m."CommunityId" AND p."Id"=m."PersonId"
                    WHERE m."CommunityId"=c.community AND m."UserId"=c.actor LIMIT 1) AS "ActorName",
                (SELECT p."Name" FROM "CommunityMemberships" m JOIN "People" p
                    ON p."CommunityId"=m."CommunityId" AND p."Id"=m."PersonId"
                    WHERE m."CommunityId"=c.community AND m."UserId"=r.actor LIMIT 1) AS "ReversedByName"
            FROM other_incomes c LEFT JOIN other_income_reversals r ON r.community=c.community AND r.income=c.id
            WHERE c.community={key.Community} AND c.source_row={key.Row} AND comunitapp_can_administer(c.community,{actor})
            ORDER BY c.recorded_at,c.id
            """).ToListAsync(ct);
        await tx.CommitAsync(ct);
        return Outcome<OtherIncomeReview>.Success(new(EuroMoney.Text(state.Available), state.Revision, state.Duplicate, history));
    }

    public async Task<Outcome<Guid>> RecordAsync(StatementCredit key, Guid actor, OtherIncomeInput input, CancellationToken ct)
    {
        await using var tx = await Context.Database.BeginTransactionAsync(ct);
        await CommunityUserRepository.LockAsync(Context, key.Community, ct);
        await FinancialPersistence.LockAsync(Context, key.Community, ct);
        var row = await FindAsync(key, actor, ct);
        if (row is null) return Outcome<Guid>.Fail(Failure.NotFound);
        var hash = SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new { key, actor, input }));
        var previous = await Context.Database.SqlQuery<byte[]>($"""
            SELECT request_hash AS "Value" FROM other_incomes WHERE community={key.Community} AND id={input.RequestId}
            """).SingleOrDefaultAsync(ct);
        if (previous is not null)
            return previous.SequenceEqual(hash) ? Outcome<Guid>.Success(input.RequestId) : Outcome<Guid>.Fail(Failure.Conflict);
        if (row.PendingCredit() is not decimal amount) return Outcome<Guid>.Fail(Failure.Conflict);
        var state = await CreditState.ReadAsync(Context, key, actor, amount, ct);
        if (state.Revision != input.Revision || state.Duplicate && !input.AcknowledgeDuplicate ||
            !EuroMoney.TryParse(input.Amount, out var value) || value > state.Available ||
            input.Available != EuroMoney.Text(state.Available)) return Outcome<Guid>.Fail(Failure.Conflict);
        var count = await Context.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO other_incomes(community,id,source_row,amount,reason,actor,request_hash,acknowledged)
            SELECT {key.Community},{input.RequestId},{key.Row},{value},{input.Reason},{actor},{hash},{input.AcknowledgeDuplicate}
            WHERE comunitapp_can_administer({key.Community},{actor}) ON CONFLICT DO NOTHING
            """, ct);
        if (count != 1) return Outcome<Guid>.Fail(Failure.Conflict);
        await tx.CommitAsync(ct);
        return Outcome<Guid>.Success(input.RequestId);
    }

    public async Task<Outcome<Guid>> ReverseAsync(StatementCredit key, Guid actor, Guid id, string reason, CancellationToken ct)
    {
        await using var tx = await Context.Database.BeginTransactionAsync(ct);
        await CommunityUserRepository.LockAsync(Context, key.Community, ct);
        await FinancialPersistence.LockAsync(Context, key.Community, ct);
        if (await FindAsync(key, actor, ct) is null) return Outcome<Guid>.Fail(Failure.NotFound);
        var previous = await Context.Database.SqlQuery<bool?>($"""
            SELECT r.actor={actor} AND r.reason={reason} AS "Value"
            FROM other_income_reversals r JOIN other_incomes c ON c.community=r.community AND c.id=r.income
            WHERE c.community={key.Community} AND c.source_row={key.Row} AND c.id={id}
            """).SingleOrDefaultAsync(ct);
        if (previous.HasValue)
            return previous.Value ? Outcome<Guid>.Success(id) : Outcome<Guid>.Fail(Failure.Conflict);
        var count = await Context.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO other_income_reversals(community,income,reason,actor)
            SELECT community,id,{reason},{actor} FROM other_incomes
            WHERE community={key.Community} AND source_row={key.Row} AND id={id}
                AND comunitapp_can_administer(community,{actor}) ON CONFLICT DO NOTHING
            """, ct);
        if (count == 0 && !await Context.Database.SqlQuery<bool>($"""
            SELECT EXISTS(SELECT 1 FROM other_incomes c JOIN other_income_reversals r
                ON c.community=r.community AND c.id=r.income WHERE c.community={key.Community} AND c.source_row={key.Row}
                AND c.id={id} AND r.actor={actor} AND r.reason={reason}) AS "Value"
            """).SingleAsync(ct)) return Outcome<Guid>.Fail(Failure.Conflict);
        await tx.CommitAsync(ct);
        return Outcome<Guid>.Success(id);
    }
}
