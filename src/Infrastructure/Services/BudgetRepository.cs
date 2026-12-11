using ComunitApp.Application.Budgets;
using ComunitApp.Application.Common;
using ComunitApp.Domain.Communities;
using Microsoft.EntityFrameworkCore;

namespace ComunitApp.Infrastructure.Services;

public sealed class BudgetRepository(CommunityDbContext db) : BaseRepository<Community>(db), IBudgetRepository
{
    private IQueryable<BudgetEntry> Entries(Guid community, Guid actor) => Context.Database.SqlQuery<BudgetEntry>($"""
        SELECT start_date AS "Start", end_date AS "End", version AS "Version", approved AS "Approved",
            reserve_rate::text AS "ReserveRate", meeting_date AS "MeetingDate", effective_from AS "EffectiveFrom", agreement AS "Agreement",
            reason AS "Reason", recorded_at AS "RecordedAt", actor AS "Actor" FROM budget_entries
        WHERE community={community} AND comunitapp_can_administer({community},{actor})
        """);

    public Task<List<BudgetEntry>> ListAsync(Guid community, Guid actor, CancellationToken ct) =>
        Entries(community, actor).OrderByDescending(entry => entry.Start).ThenByDescending(entry => entry.Version).ToListAsync(ct);

    public async Task<BudgetDetails?> ReadAsync(Guid community, DateOnly start, int version, Guid actor, CancellationToken ct)
    {
        var entry = await Entries(community, actor).SingleOrDefaultAsync(row => row.Start == start && row.Version == version, ct);
        if (entry is null) return null;
        var lines = await Context.Database.SqlQuery<BudgetLine>($"""
            SELECT category AS "Id", name AS "Name", amount::text AS "Amount" FROM budget_lines
            WHERE community={community} AND start_date={start} AND version={version}
            AND comunitapp_can_administer({community},{actor}) ORDER BY name, category
            """).ToListAsync(ct);
        return new(entry, lines);
    }

    private async Task<bool> LockAsync(Guid community, Guid actor, CancellationToken ct) =>
        (await Context.Database.SqlQuery<int>($"""
            SELECT 1 AS "Value" FROM "Communities" WHERE "Id"={community}
            AND comunitapp_can_administer({community},{actor}) FOR UPDATE
            """).ToListAsync(ct)).Count == 1;

    public async Task<Outcome<int>> SaveAsync(Guid community, DateOnly start, DraftBudget draft, Guid actor, CancellationToken ct)
    {
        await using var tx = await Context.Database.BeginTransactionAsync(ct);
        if (!await LockAsync(community, actor, ct)) return Outcome<int>.Fail(Failure.NotFound);
        var entries = Entries(community, actor);
        var current = await entries.Where(e => e.Start == start).OrderByDescending(e => e.Version).FirstOrDefaultAsync(ct);
        if ((current?.Version ?? 0) != draft.ExpectedVersion ||
            (current is null && await entries.AnyAsync(e => e.Start <= draft.End && e.End >= start, ct)))
            return Outcome<int>.Fail(Failure.Conflict);
        var version = draft.ExpectedVersion + 1;
        var inserted = await Context.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO budget_entries (community,start_date,end_date,version,approved,reserve_rate,actor)
            SELECT {community},{start},{draft.End},{version},false,CAST({draft.ReserveRate} AS numeric),{actor}
            WHERE comunitapp_can_administer({community},{actor})
            """, ct);
        if (inserted == 0) return Outcome<int>.Fail(Failure.NotFound);
        var ids = draft.Lines.Select(line => line.Id).ToArray();
        var amounts = draft.Lines.Select(line => line.Amount).ToArray();
        var added = await Context.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO budget_lines (community,start_date,version,category,name,amount)
            SELECT {community},{start},{version},c."Id",c."Name",CAST(l.amount AS numeric)
            FROM unnest({ids},{amounts}) AS l(id,amount)
            JOIN "ExpenseCategories" c ON c."Id"=l.id AND c."CommunityId"={community}
            WHERE comunitapp_can_administer({community},{actor})
            """, ct);
        if (added != ids.Length) return Outcome<int>.Invalid("lines", "budget.category.invalid");
        await tx.CommitAsync(ct);
        return Outcome<int>.Success(version);
    }

    public async Task<Outcome<int>> ApproveAsync(Guid community, DateOnly start, ApproveBudget approval, Guid actor, CancellationToken ct)
    {
        await using var tx = await Context.Database.BeginTransactionAsync(ct);
        if (!await LockAsync(community, actor, ct)) return Outcome<int>.Fail(Failure.NotFound);
        var entries = Entries(community, actor).Where(entry => entry.Start == start);
        var latest = await entries.OrderByDescending(entry => entry.Version).FirstOrDefaultAsync(ct);
        if (latest is null) return Outcome<int>.Fail(Failure.NotFound);
        if (latest.Version != approval.ExpectedVersion || latest.Approved) return Outcome<int>.Fail(Failure.Conflict);
        if (string.IsNullOrWhiteSpace(approval.Reason) && await entries.AnyAsync(entry => entry.Approved, ct))
            return Outcome<int>.Invalid("reason", "budget.revision.reason.required");
        var version = latest.Version + 1;
        var inserted = await Context.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO budget_entries (community,start_date,end_date,version,approved,reserve_rate,actor,meeting_date,effective_from,agreement,reason)
            SELECT community,start_date,end_date,{version},true,reserve_rate,{actor},{approval.MeetingDate},{approval.EffectiveFrom},{approval.Agreement.Trim()},{approval.Reason?.Trim()}
            FROM budget_entries WHERE community={community} AND start_date={start} AND version={latest.Version}
            AND comunitapp_can_administer({community},{actor})
            """, ct);
        if (inserted == 0) return Outcome<int>.Fail(Failure.NotFound);
        var copied = await Context.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO budget_lines (community,start_date,version,category,name,amount)
            SELECT community,start_date,{version},category,name,amount FROM budget_lines
            WHERE community={community} AND start_date={start} AND version={latest.Version}
            AND comunitapp_can_administer({community},{actor})
            """, ct);
        if (copied == 0) return Outcome<int>.Fail(Failure.Conflict);
        await tx.CommitAsync(ct);
        return Outcome<int>.Success(version);
    }
}
