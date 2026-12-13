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
                c.replacement AS "Replacement", c.reason AS "Reason", c.actor AS "Actor", c.recorded_at AS "RecordedAt"
            FROM expense_corrections c JOIN "Expenses" e ON e."CommunityId"=c.community AND e."Id"=c.original
            WHERE c.community={community} AND comunitapp_can_administer(c.community,{actor})
            """);

    public async Task<IReadOnlyList<ExpenseCorrection>> HistoryAsync(Guid community, Guid actor, PageQuery page, CancellationToken ct) =>
        await History(Context, community, actor).OrderByDescending(c => c.RecordedAt).ThenBy(c => c.Original)
            .Skip(page.Offset).Take(page.Limit).ToListAsync(ct);

    internal static IQueryable<Expense> Eligible(CommunityDbContext db, Guid community, Guid actor) =>
        db.Expenses.FromSqlRaw("SELECT * FROM correctable_expenses").AsNoTracking()
            .Where(e => e.CommunityId == community && db.CanAdminister(community, actor));

    public async Task<Outcome<Guid>> RecordAsync(Guid community, Guid original, Guid actor, Guid requestId,
        string reason, Expense? replacement, CancellationToken ct)
    {
        await using var tx = await Context.Database.BeginTransactionAsync(ct);
        await FinancialPersistence.LockAsync(Context, community, ct);
        var source = await FinancialPersistence.AllExpenses(Context, community, actor).SingleOrDefaultAsync(e => e.Id == original, ct);
        if (source is null) return Outcome<Guid>.Fail(Failure.NotFound);
        var hash = SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new {
            original, actor, reason, Id = replacement?.Id, Category = replacement?.CategoryId, Date = replacement?.Date,
            Description = replacement?.Description, Amount = replacement is null ? null : EuroMoney.Text(replacement.Amount)
        }));
        var previous = await Context.Database.SqlQuery<byte[]>($"""
            SELECT request_hash AS "Value" FROM expense_corrections WHERE community={community} AND request_id={requestId}
            """).SingleOrDefaultAsync(ct);
        var result = Outcome<Guid>.Success(replacement?.Id ?? original);
        if (previous is not null) return previous.SequenceEqual(hash) ? result : Outcome<Guid>.Fail(Failure.Conflict);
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
}
