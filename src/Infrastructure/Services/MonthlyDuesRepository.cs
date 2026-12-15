using System.Data;
using ComunitApp.Application.Common;
using ComunitApp.Application.Dues;
using ComunitApp.Domain.Communities;
using ComunitApp.Domain.Dues;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ComunitApp.Infrastructure.Services;

public sealed class MonthlyDuesRepository(CommunityDbContext db) : BaseRepository<Community>(db), IMonthlyDuesRepository
{
    public async Task<Outcome<T>> WithinSnapshotAsync<T>(Guid community, Guid actor, bool writing,
        Func<Task<Outcome<T>>> operation, CancellationToken ct)
    {
        try
        {
            await using var tx = await Context.Database.BeginTransactionAsync(
                writing ? IsolationLevel.Serializable : IsolationLevel.RepeatableRead, ct);
            if (writing)
            {
                var locked = await Context.Database.SqlQuery<int>($"""
                    SELECT 1 AS "Value" FROM "Communities" WHERE "Id"={community}
                    AND comunitapp_can_administer({community},{actor}) FOR UPDATE
                    """).ToListAsync(ct);
                if (locked.Count == 0) return Outcome<T>.Fail(Failure.NotFound);
            }
            else if (!await ReadOnlyQuery.AnyAsync(row => row.Id == community && Context.CanAdminister(community, actor), ct))
                return Outcome<T>.Fail(Failure.NotFound);

            var result = await operation();
            if (result.Error is null) await tx.CommitAsync(ct);
            return result;
        }
        catch (PostgresException exception) when (exception.SqlState == PostgresErrorCodes.SerializationFailure)
        {
            return Outcome<T>.Fail(Failure.Conflict);
        }
    }

    private IQueryable<DueMonthEntry> Entries(Guid community, Guid actor) => Context.Database.SqlQuery<DueMonthEntry>($"""
        SELECT id AS "Id", start_date AS "BudgetStart", version AS "BudgetVersion", period AS "Period",
            due_date AS "DueDate", setting_revision AS "SettingsRevision", collection_name AS "CollectionName",
            reserve_name AS "ReserveName", recorded_at AS "RecordedAt"
        FROM monthly_dues WHERE community={community} AND comunitapp_can_administer({community},{actor})
        """);

    public Task<List<DueMonthEntry>> ListAsync(Guid community, Guid actor, CancellationToken ct) =>
        Entries(community, actor).OrderByDescending(entry => entry.DueDate).ToListAsync(ct);

    public async Task<ConsolidatedDueMonth?> ReadAsync(Guid community, Guid id, Guid actor, CancellationToken ct)
    {
        var entry = await Entries(community, actor).SingleOrDefaultAsync(row => row.Id == id, ct);
        if (entry is null) return null;
        var properties = await Context.Database.SqlQuery<DuePropertyEntry>($"""
            SELECT d.property AS "PropertyId", d.property_name AS "PropertyName", d.ordinary AS "Ordinary",
                d.reserve AS "Reserve", coalesce(r.ownership,d.ownership) AS "OwnershipId", coalesce(r.payer_name,d.payer_name) AS "PayerName",
                r.id AS "ReceiptId", r.issued_at AS "IssuedAt", balance.remaining::text AS "Remaining",
                coalesce(r.cancelled,false) AS "Cancelled"
            FROM monthly_dues_properties d LEFT JOIN ordinary_receipt_state r USING (community,batch,property)
            LEFT JOIN receipt_balances balance ON balance.community=r.community AND balance.id=r.id AND balance.kind='Ordinary'
            WHERE d.community={community} AND d.batch={id} AND comunitapp_can_administer({community},{actor})
            ORDER BY d.property_name, d.property
            """).ToListAsync(ct);
        return new(entry, properties);
    }

    public Task<int> IssueReceiptsAsync(Guid community, Guid id, Guid actor, CancellationToken ct) =>
        Context.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO ordinary_receipts (community,batch,property,actor)
            SELECT community,batch,property,{actor} FROM monthly_dues_properties
            WHERE community={community} AND batch={id} AND ordinary + reserve > 0
                AND comunitapp_can_administer({community},{actor})
            ON CONFLICT (community,batch,property) DO NOTHING
            """, ct);

    public async Task<ExistingDueMonth?> FindAsync(Guid community, DateOnly start, int period, DateOnly due, Guid actor, CancellationToken ct)
    {
        var rows = await Context.Database.SqlQuery<ExistingDueMonth>($"""
            SELECT id AS "Id", request_hash AS "RequestHash" FROM monthly_dues
            WHERE community={community} AND comunitapp_can_administer({community},{actor})
                AND ((start_date={start} AND period={period}) OR
                    (EXTRACT(YEAR FROM due_date)={due.Year} AND EXTRACT(MONTH FROM due_date)={due.Month}))
            ORDER BY due_date LIMIT 1
            """).ToListAsync(ct);
        return rows.SingleOrDefault();
    }

    public Task<List<DuePeriodAmounts>> AmountsAsync(Guid community, DateOnly start, Guid actor, CancellationToken ct) =>
        Context.Database.SqlQuery<DuePeriodAmounts>($"""
            SELECT d.period AS "Period", p.property AS "PropertyId", p.ordinary AS "Ordinary", p.reserve AS "Reserve"
            FROM monthly_dues d JOIN monthly_dues_properties p ON p.community=d.community AND p.batch=d.id
            WHERE d.community={community} AND d.start_date={start} AND comunitapp_can_administer({community},{actor})
            """).ToListAsync(ct);

    public async Task<bool> InsertAsync(Guid community, DueMonthEntry entry, string requestHash,
        IReadOnlyList<DuePropertyEntry> properties, Guid actor, CancellationToken ct)
    {
        var inserted = await Context.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO monthly_dues (community,id,start_date,version,setting_revision,period,due_date,request_hash,
                collection_name,reserve_name,actor,recorded_at)
            SELECT {community},{entry.Id},{entry.BudgetStart},{entry.BudgetVersion},{entry.SettingsRevision},
                {entry.Period},{entry.DueDate},{requestHash},{entry.CollectionName},{entry.ReserveName},{actor},{entry.RecordedAt}
            WHERE comunitapp_can_administer({community},{actor})
            ON CONFLICT DO NOTHING
            """, ct);
        if (inserted != 1) return false;

        var ids = properties.Select(row => row.PropertyId).ToArray();
        var names = properties.Select(row => row.PropertyName).ToArray();
        var ordinary = properties.Select(row => row.Ordinary).ToArray();
        var reserve = properties.Select(row => row.Reserve).ToArray();
        var ownership = properties.Select(row => row.OwnershipId).ToArray();
        var payers = properties.Select(row => row.PayerName).ToArray();
        var count = await Context.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO monthly_dues_properties (community,batch,property,property_name,ordinary,reserve,ownership,payer_name)
            SELECT {community},{entry.Id},p.id,p.name,p.ordinary,p.reserve,p.ownership,p.payer
            FROM unnest({ids},{names},{ordinary},{reserve},{ownership},{payers}) AS p(id,name,ordinary,reserve,ownership,payer)
            WHERE comunitapp_can_administer({community},{actor})
            """, ct);
        return count == properties.Count;
    }
}
