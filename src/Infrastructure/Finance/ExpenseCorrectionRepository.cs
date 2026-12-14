using System.Security.Cryptography;
using System.Text.Json;
using ComunitApp.Application.Common;
using ComunitApp.Application.Finance;
using ComunitApp.Domain.Expenses;
using ComunitApp.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;

namespace ComunitApp.Infrastructure.Finance;

public sealed class ExpenseCorrectionRepository(CommunityDbContext db)
    : BaseRepository<Expense>(db), IExpenseCorrectionRepository
{
    internal static IQueryable<ExpenseCorrection> History(CommunityDbContext db, Guid community, Guid actor) =>
        db.Database.SqlQuery<ExpenseCorrection>($"""
            SELECT c.original AS "Original", e."Description", e."Amount"::text AS "Amount",
                c.replacement AS "Replacement", c.reason AS "Reason", c.actor AS "Actor", c.recorded_at AS "RecordedAt",
                0 AS "Revision", NULL::text AS "PreviousCategory", NULL::text AS "Category", NULL::text AS "NewDescription"
            FROM expense_corrections c JOIN classified_expenses e ON e."CommunityId"=c.community AND e."Id"=c.original
            WHERE c.community={community} AND comunitapp_can_administer(c.community,{actor})
            UNION ALL
            SELECT c.expense, c.previous_description, e."Amount"::text, NULL::uuid, c.reason, c.actor,
                c.recorded_at, c.revision, old."Name", next."Name", c.description
            FROM expense_classifications c
            JOIN "Expenses" e ON e."CommunityId"=c.community AND e."Id"=c.expense
            JOIN "ExpenseCategories" old ON old."CommunityId"=c.community AND old."Id"=c.previous_category
            JOIN "ExpenseCategories" next ON next."CommunityId"=c.community AND next."Id"=c.category
            WHERE c.community={community} AND comunitapp_can_administer(c.community,{actor})
            """);

    public async Task<IReadOnlyList<ExpenseCorrection>> HistoryAsync(Guid community, Guid actor, PageQuery page, CancellationToken ct) =>
        await History(Context, community, actor).OrderByDescending(c => c.RecordedAt).ThenBy(c => c.Original).ThenByDescending(c => c.Revision)
            .Skip(page.Offset).Take(page.Limit).ToListAsync(ct);

    internal static IQueryable<Expense> Eligible(CommunityDbContext db, Guid community, Guid actor) =>
        db.Expenses.FromSqlRaw("SELECT * FROM correctable_expenses").AsNoTracking()
            .Where(e => e.CommunityId == community && db.CanAdminister(community, actor));

    public async Task<Outcome<Guid>> RecordAsync(Guid community, Guid original, Guid actor, Guid requestId,
        string reason, Expense? replacement, CancellationToken ct, int revision = 0, ExpenseClassification? classification = null)
    {
        await using var tx = await Context.Database.BeginTransactionAsync(ct);
        await FinancialPersistence.LockAsync(Context, community, ct);
        var source = await FinancialPersistence.ClassifiedExpenses(Context, community, actor).SingleOrDefaultAsync(e => e.Id == original, ct);
        if (source is null) return Outcome<Guid>.Fail(Failure.NotFound);
        var hash = SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new {
            original, actor, reason, Id = replacement?.Id, Category = replacement?.CategoryId, Date = replacement?.Date,
            Description = replacement?.Description, Amount = replacement is null ? null : EuroMoney.Text(replacement.Amount)
        }));
        if (revision != 0) hash = SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new { hash, revision }));
        var previous = await Context.Database.SqlQuery<byte[]>($"""
            SELECT request_hash AS "Value" FROM expense_corrections WHERE community={community} AND request_id={requestId}
            """).SingleOrDefaultAsync(ct);
        var result = Outcome<Guid>.Success(replacement?.Id ?? original);
        if (previous is not null) return classification is null && previous.SequenceEqual(hash) ? result : Outcome<Guid>.Fail(Failure.Conflict);
        var replay = await Context.Database.SqlQuery<bool?>($"""
            SELECT expense={original} AND actor={actor} AND reason={reason} AND revision={revision + 1}
                AND category={classification?.CategoryId ?? Guid.Empty} AND description={classification?.Description ?? ""}
                AS "Value" FROM expense_classifications WHERE community={community} AND request_id={requestId}
            """).SingleOrDefaultAsync(ct);
        if (replay.HasValue) return replay.Value ? result : Outcome<Guid>.Fail(Failure.Conflict);
        var current = await Context.Database.SqlQuery<int>($"""
            SELECT COALESCE(max(revision),0) AS "Value" FROM expense_classifications
            WHERE community={community} AND expense={original}
            """).SingleAsync(ct);
        if (current != revision) return Outcome<Guid>.Fail(Failure.Conflict);
        if (classification is not null)
        {
            if (replacement is not null || !await ClassifyAsync(source, actor, requestId, revision, classification, reason, ct))
                return Outcome<Guid>.Fail(Failure.Conflict);
            await tx.CommitAsync(ct);
            return result;
        }
        if (!await Eligible(Context, community, actor).AnyAsync(e => e.Id == original, ct))
            return Outcome<Guid>.Fail(Failure.Conflict);
        if (replacement is not null)
        {
            if (replacement.CommunityId != community || replacement.CreatedByUserId != actor ||
                replacement.Origin != "Manual" || replacement.Id != requestId ||
                (source.CategoryId == replacement.CategoryId && source.Date == replacement.Date &&
                 source.Description == replacement.Description && source.Amount == replacement.Amount))
                return Outcome<Guid>.Fail(Failure.Conflict);
            if (await FinancialPersistence.InsertExpenseAsync(Context, replacement, ct) != 1)
                return Outcome<Guid>.Fail(Failure.NotFound);
        }
        var count = await Context.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO expense_corrections(community,original,replacement,request_id,request_hash,reason,actor)
            SELECT {community},{original},{replacement?.Id},{requestId},{hash},{reason},{actor}
            WHERE comunitapp_can_administer({community},{actor})
            """, ct);
        if (count != 1) return Outcome<Guid>.Fail(Failure.NotFound);
        await tx.CommitAsync(ct);
        return result;
    }

    private async Task<bool> ClassifyAsync(Expense source, Guid actor, Guid request, int revision,
        ExpenseClassification change, string reason, CancellationToken ct)
    {
        if (source.Description == change.Description && source.CategoryId == change.CategoryId) return false;
        return await Context.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO expense_classifications(community,expense,revision,request_id,actor,reason,
                previous_description,previous_category,description,category)
            SELECT e."CommunityId",e."Id",{revision + 1},{request},{actor},{reason},
                e."Description",e."CategoryId",{change.Description},{change.CategoryId}
            FROM current_expenses e
            WHERE e."CommunityId"={source.CommunityId} AND e."Id"={source.Id}
                AND comunitapp_can_administer(e."CommunityId",{actor})
                AND EXISTS (SELECT 1 FROM "ExpenseCategories" c
                    WHERE c."CommunityId"=e."CommunityId" AND c."Id"={change.CategoryId})
                AND NOT EXISTS (SELECT 1 FROM correctable_expenses m
                    WHERE m."CommunityId"=e."CommunityId" AND m."Id"=e."Id")
            ON CONFLICT DO NOTHING
            """, ct) == 1;
    }
}
