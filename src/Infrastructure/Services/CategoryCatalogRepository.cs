using ComunitApp.Application.Common;
using ComunitApp.Application.Expenses;
using ComunitApp.Domain.Expenses;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ComunitApp.Infrastructure.Services;

public sealed class CategoryCatalogRepository(CommunityDbContext db) : BaseRepository<ExpenseCategory>(db), ICategoryCatalog
{
    private Task<bool> AllowedAsync(Guid? community, Guid actor, CancellationToken ct) =>
        community is Guid id
            ? Context.Communities.AnyAsync(c => c.Id == id && Context.CanAdminister(id, actor), ct)
            : (from u in Context.UserRoles join r in Context.Roles on u.RoleId equals r.Id
               where u.UserId == actor && r.NormalizedName == "GLOBALADMINISTRATOR" select u).AnyAsync(ct);

    public async Task<CatalogSnapshot?> ReadAsync(Guid? community, Guid actor, CancellationToken ct)
    {
        if (!await AllowedAsync(community, actor, ct)) return null;
        var global = !community.HasValue;
        var items = await Context.Database.SqlQuery<CatalogItem>($"""
            SELECT id AS "Id", NULL::uuid AS "GroupId", name AS "Name", active AS "Active", version AS "Version"
            FROM "ExpenseCategoryTemplateGroups" WHERE active OR {global}
            UNION ALL
            SELECT t.id, t.group_id, t.name, t.active, t.version FROM "ExpenseCategoryTemplates" t
            JOIN "ExpenseCategoryTemplateGroups" g ON g.id=t.group_id
            WHERE (t.active AND g.active) OR {global} ORDER BY "Name"
            """).ToListAsync(ct);
        var existing = community is Guid id ? await Context.Database.SqlQuery<LocalCategory>($"""
            SELECT "Name",template_id AS "TemplateId" FROM "ExpenseCategories"
            WHERE "CommunityId"={id} AND comunitapp_can_administer({id},{actor})
            """).ToListAsync(ct) : [];
        return new(items, existing);
    }

    public async Task<Outcome<bool>> ChangeAsync(CatalogChange change, Guid actor, CancellationToken ct)
    {
        await using var tx = await Context.Database.BeginTransactionAsync(ct);
        if (!await AllowedAsync(null, actor, ct)) return Outcome<bool>.Fail(Failure.Forbidden);
        var key = ExpenseCategory.NormalizeName(change.Name);
        var id = change.Id ?? Guid.NewGuid();
        try
        {
            FormattableString command;
            if (change.GroupId is Guid group)
                command = $"""
                  INSERT INTO "ExpenseCategoryTemplates"(id,group_id,name,normalized,active,actor)
                  SELECT {id},{group},{change.Name},{key},{change.Active},{actor}
                  WHERE {change.Version}=0 OR EXISTS (SELECT 1 FROM "ExpenseCategoryTemplates" WHERE id={id})
                  ON CONFLICT(id) DO UPDATE SET name=excluded.name, normalized=excluded.normalized,
                    active=excluded.active, actor=excluded.actor, group_id=excluded.group_id, version="ExpenseCategoryTemplates".version+1
                  WHERE "ExpenseCategoryTemplates".version={change.Version}
                  """;
            else
                command = $"""
                  INSERT INTO "ExpenseCategoryTemplateGroups"(id,name,normalized,active,actor)
                  SELECT {id},{change.Name},{key},{change.Active},{actor}
                  WHERE {change.Version}=0 OR EXISTS (SELECT 1 FROM "ExpenseCategoryTemplateGroups" WHERE id={id})
                  ON CONFLICT(id) DO UPDATE SET name=excluded.name, normalized=excluded.normalized,
                    active=excluded.active, actor=excluded.actor, version="ExpenseCategoryTemplateGroups".version+1
                  WHERE "ExpenseCategoryTemplateGroups".version={change.Version}
                  """;
            if (await Context.Database.ExecuteSqlInterpolatedAsync(command, ct) != 1)
                return Outcome<bool>.Fail(Failure.Conflict);
            await tx.CommitAsync(ct);
            return Outcome<bool>.Success(true);
        }
        catch (PostgresException e) when (e.SqlState is PostgresErrorCodes.UniqueViolation or PostgresErrorCodes.ForeignKeyViolation)
        {
            return Outcome<bool>.Fail(Failure.Conflict);
        }
    }

    public async Task<Outcome<CopyResult>> CopyAsync(Guid community, Guid actor, CategoryCopy[] copies, DateTimeOffset at, CancellationToken ct)
    {
        await using var tx = await Context.Database.BeginTransactionAsync(ct);
        await Finance.FinancialPersistence.LockAsync(Context, community, ct);
        if (!await AllowedAsync(community, actor, ct)) return Outcome<CopyResult>.Fail(Failure.NotFound);
        var created = 0;
        foreach (var copy in copies)
        {
            if (copy.TemplateId is Guid template)
            {
                var current = await Context.Database.SqlQuery<Guid>($"""
                    SELECT t.id AS "Value" FROM "ExpenseCategoryTemplates" t
                    JOIN "ExpenseCategoryTemplateGroups" g ON g.id=t.group_id
                    WHERE t.id={template} AND t.version={copy.Version} AND t.active AND g.active FOR SHARE
                    """).ToListAsync(ct);
                if (current.Count != 1) return Outcome<CopyResult>.Fail(Failure.Conflict);
            }
            var category = new ExpenseCategory(community, Guid.NewGuid(), copy.Name, copy.Description);
            var reason = copy.TemplateId.HasValue ? "Importació del catàleg" : "Importació de categories";
            var revision = new ExpenseCategoryRevision(community, category.Id, Guid.NewGuid(), 1, category.Name,
                category.Description, reason, actor, at);
            var count = await Context.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO "ExpenseCategories" ("CommunityId","Id","Name","NormalizedName","Description","Version",template_id)
                SELECT {community},{category.Id},{category.Name},{category.NormalizedName},{category.Description},1,{copy.TemplateId}
                WHERE comunitapp_can_administer({community},{actor}) ON CONFLICT DO NOTHING
                """, ct);
            if (count == 0) continue;
            await ExpenseCategoryRepository.InsertRevisionAsync(Context, revision, ct);
            created++;
        }
        if (!await AllowedAsync(community, actor, ct)) return Outcome<CopyResult>.Fail(Failure.NotFound);
        await tx.CommitAsync(ct);
        return Outcome<CopyResult>.Success(new(created, copies.Length - created));
    }
}
