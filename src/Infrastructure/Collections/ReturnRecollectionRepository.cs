using ComunitApp.Application.Collections;
using ComunitApp.Application.Common;
using ComunitApp.Infrastructure.Finance;
using Microsoft.EntityFrameworkCore;

namespace ComunitApp.Infrastructure.Collections;

public sealed class ReturnRecollectionRepository(CommunityDbContext db) : IReturnRecollectionRepository
{
    public async Task<Outcome<ReturnRecollection>> RecordAsync(
        Guid community, Guid actor, Guid bankReturn, string note, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await FinancialPersistence.LockAsync(db, community, ct);
        var existing = await Read(community, actor, bankReturn).SingleOrDefaultAsync(ct);
        if (existing is not null)
            return existing.Note == note
                ? Outcome<ReturnRecollection>.Success(existing)
                : Outcome<ReturnRecollection>.Fail(Failure.Conflict);

        // Only an active return of this community can be approved; a cancelled one no longer blocks anything.
        var inserted = await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO return_recollections (community, bank_return, note, actor)
            SELECT t.community, t.id, {note}, {actor} FROM current_returns t
            WHERE t.community={community} AND t.id={bankReturn} AND comunitapp_can_administer({community},{actor})
            """, ct);
        if (inserted == 0) return Outcome<ReturnRecollection>.Fail(Failure.NotFound);
        var saved = await Read(community, actor, bankReturn).SingleAsync(ct);
        await tx.CommitAsync(ct);
        return Outcome<ReturnRecollection>.Success(saved);
    }

    private IQueryable<ReturnRecollection> Read(Guid community, Guid actor, Guid bankReturn) =>
        db.Database.SqlQuery<ReturnRecollection>($"""
            SELECT bank_return AS "ReturnId", note AS "Note", actor AS "RecordedBy", recorded_at AS "RecordedAt"
            FROM return_recollections
            WHERE community={community} AND bank_return={bankReturn} AND comunitapp_can_administer({community},{actor})
            """);
}
