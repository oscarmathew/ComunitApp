using ComunitApp.Application.Common;
using ComunitApp.Application.Finance;
using ComunitApp.Domain.Expenses;
using Microsoft.EntityFrameworkCore;
using ComunitApp.Infrastructure.Services;
namespace ComunitApp.Infrastructure.Finance;

internal static class FinancialPersistence
{
    public static Task<int> LockAsync(CommunityDbContext db, Guid community, CancellationToken ct) =>
        db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtext({community.ToString()}))", ct);
    public static IQueryable<Expense> Expenses(CommunityDbContext db, Guid community, Guid user) => db.Expenses.AsNoTracking().Where(e => e.CommunityId == community &&
        db.CommunityMemberships.Any(m => m.CommunityId == community && m.UserId == user && m.IsAdministrator));
    public static Task<int> InsertExpenseAsync(CommunityDbContext db, Expense e, CancellationToken ct) => db.Database.ExecuteSqlInterpolatedAsync($"""
        INSERT INTO "Expenses" ("CommunityId", "Id", "CategoryId", "Date", "Description", "Amount", "Currency", "Origin", "CreatedByUserId", "CreatedAt")
        SELECT {e.CommunityId}, {e.Id}, {e.CategoryId}, {e.Date}, {e.Description}, {e.Amount}, {e.Currency}, {e.Origin}, {e.CreatedByUserId}, {e.CreatedAt}
        WHERE EXISTS (SELECT 1 FROM "CommunityMemberships" WHERE "CommunityId"={e.CommunityId} AND "UserId"={e.CreatedByUserId} AND "IsEnabled" AND "IsAdministrator")
        AND EXISTS (SELECT 1 FROM "ExpenseCategories" WHERE "CommunityId"={e.CommunityId} AND "Id"={e.CategoryId})
        ON CONFLICT ("CommunityId", "Id") DO NOTHING
        """, ct);
    public static async Task<IReadOnlyList<ExpenseDetails>> DetailsAsync(CommunityDbContext db, IQueryable<Expense> query, CancellationToken ct)
    {
        var rows = await (from e in query join c in db.ExpenseCategories.AsNoTracking() on new {e.CommunityId, Id=e.CategoryId} equals new {c.CommunityId,c.Id}
            select new {Expense=e, CategoryName=c.Name}).ToListAsync(ct);
        return rows.Select(row => new ExpenseDetails(row.Expense.Id,row.Expense.CategoryId,row.CategoryName,row.Expense.Date,row.Expense.Description,
            EuroMoney.Text(row.Expense.Amount),row.Expense.Currency,row.Expense.Origin,row.Expense.CreatedAt)).ToArray();
    }
}
public sealed class ExpenseRepository(CommunityDbContext db) : BaseRepository<Expense>(db), IExpenseRepository
{
    public async Task<IReadOnlyList<ExpenseDetails>> ListAsync(Guid community, Guid user, PageQuery page, CancellationToken ct)
    {
        var query = FinancialPersistence.Expenses(Context,community,user);
        if (!string.IsNullOrWhiteSpace(page.Search)) query=query.Where(e=>e.Description.Contains(page.Search));
        IOrderedQueryable<Expense> ordered = page.SortBy switch {
            "description" => page.Descending ? query.OrderByDescending(e=>e.Description) : query.OrderBy(e=>e.Description),
            "amount" => page.Descending ? query.OrderByDescending(e=>e.Amount) : query.OrderBy(e=>e.Amount),
            _ => page.Descending ? query.OrderByDescending(e=>e.Date) : query.OrderBy(e=>e.Date),
        };
        return await FinancialPersistence.DetailsAsync(Context,ordered.ThenBy(e=>e.Id).Skip(page.Offset).Take(page.Limit),ct);
    }
    public async Task<ExpenseDetails?> GetAsync(Guid community, Guid expense, Guid user, CancellationToken ct) =>
        (await FinancialPersistence.DetailsAsync(Context,FinancialPersistence.Expenses(Context,community,user).Where(e=>e.Id==expense),ct)).SingleOrDefault();
    public async Task<FinancialWrite<ExpenseDetails>> CreateAsync(Expense expense, CancellationToken ct)
    {
        await using var tx=await Context.Database.BeginTransactionAsync(ct); await FinancialPersistence.LockAsync(Context,expense.CommunityId,ct);
        var old=await FinancialPersistence.Expenses(Context,expense.CommunityId,expense.CreatedByUserId).SingleOrDefaultAsync(e=>e.Id==expense.Id,ct);
        if (old is not null)
        {
            var same=old.CreatedByUserId==expense.CreatedByUserId&&old.Date==expense.Date&&old.Description==expense.Description&&old.Amount==expense.Amount&&old.CategoryId==expense.CategoryId&&old.Origin==expense.Origin;
            return new(same?FinancialWriteStatus.Existing:FinancialWriteStatus.Conflict,same?await GetAsync(expense.CommunityId,expense.Id,expense.CreatedByUserId,ct):null);
        }
        if (await FinancialPersistence.InsertExpenseAsync(Context,expense,ct)==0) return new(FinancialWriteStatus.NotFound);
        var result=(await FinancialPersistence.DetailsAsync(Context,Context.Expenses.AsNoTracking().Where(e=>e.CommunityId==expense.CommunityId&&e.Id==expense.Id),ct)).Single();
        await tx.CommitAsync(ct); return new(FinancialWriteStatus.Written,result);
    }
}
