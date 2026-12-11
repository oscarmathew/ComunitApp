using ComunitApp.Application.Common;
using ComunitApp.Application.Dues;
using ComunitApp.Domain.Communities;
using Microsoft.EntityFrameworkCore;

namespace ComunitApp.Infrastructure.Services;

public sealed class DuesSettingsRepository(CommunityDbContext db) : BaseRepository<Community>(db), IDuesSettingsRepository
{
    private sealed record SettingRow(int Revision, Guid Collection, Guid? Reserve, Guid Category, Guid Rule);

    public async Task<DuesSettings> ReadAsync(Guid community, DateOnly start, int version, Guid actor, CancellationToken ct)
    {
        var rows = await Context.Database.SqlQuery<SettingRow>($"""
            SELECT revision AS "Revision", collection AS "Collection", reserve AS "Reserve",
                category AS "Category", rule_id AS "Rule"
            FROM (SELECT * FROM dues_settings WHERE community={community} AND start_date={start}
                AND version={version} AND comunitapp_can_administer({community},{actor})
                ORDER BY revision DESC LIMIT 1) s
            JOIN dues_settings_rules USING (community,start_date,version,revision)
            ORDER BY category
            """).ToListAsync(ct);
        return rows.Count == 0 ? new(0, null, null, []) :
            new(rows[0].Revision, rows[0].Collection, rows[0].Reserve,
                rows.Select(row => new CategoryRule(row.Category, row.Rule)).ToList());
    }

    public async Task<Outcome<int>> AppendAsync(Guid community, SaveDuesSettings request, Guid actor, CancellationToken ct)
    {
        var input = request.Preview;
        var start = input.BudgetStart;
        var version = input.BudgetVersion;
        await using var tx = await Context.Database.BeginTransactionAsync(ct);
        var locked = await Context.Database.SqlQuery<int>($"""
            SELECT 1 AS "Value" FROM "Communities" WHERE "Id"={community}
            AND comunitapp_can_administer({community},{actor}) FOR UPDATE
            """).ToListAsync(ct);
        if (locked.Count == 0) return Outcome<int>.Fail(Failure.NotFound);

        var current = await ReadAsync(community, start, version, actor, ct);
        if (current.Revision != request.ExpectedRevision) return Outcome<int>.Fail(Failure.Conflict);
        if (current.CollectionAccountId == input.CollectionAccountId && current.ReserveAccountId == input.ReserveAccountId
            && current.Rules.ToHashSet().SetEquals(input.Rules)) return Outcome<int>.Success(current.Revision);

        var revision = current.Revision + 1;
        var inserted = await Context.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO dues_settings (community,start_date,version,revision,collection,reserve,actor)
            SELECT {community},{start},{version},{revision},{input.CollectionAccountId},{input.ReserveAccountId},{actor}
            WHERE comunitapp_can_administer({community},{actor})
            AND {version} = (SELECT max(version) FROM budget_entries WHERE community={community} AND start_date={start}
                AND approved AND {input.DueDate} BETWEEN effective_from AND end_date)
            """, ct);
        if (inserted != 1) return Outcome<int>.Fail(Failure.Conflict);
        var categories = input.Rules.Select(row => row.CategoryId).ToArray();
        var rules = input.Rules.Select(row => row.RuleId).ToArray();
        var added = await Context.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO dues_settings_rules (community,start_date,version,revision,category,rule_id)
            SELECT {community},{start},{version},{revision},r.category,r.rule_id
            FROM unnest({categories},{rules}) AS r(category,rule_id)
            WHERE comunitapp_can_administer({community},{actor})
            """, ct);
        if (added != categories.Length) return Outcome<int>.Fail(Failure.Conflict);
        await tx.CommitAsync(ct);
        return Outcome<int>.Success(revision);
    }
}
