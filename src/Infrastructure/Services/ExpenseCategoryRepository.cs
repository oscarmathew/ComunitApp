using ComunitApp.Application.Common;
using ComunitApp.Application.Expenses;
using ComunitApp.Domain.Expenses;
using Microsoft.EntityFrameworkCore;
using Npgsql;
namespace ComunitApp.Infrastructure.Services;

public sealed class ExpenseCategoryRepository(CommunityDbContext db) : BaseRepository<ExpenseCategory>(db), IExpenseCategoryRepository
{
    private IQueryable<ExpenseCategory> Authorized(Guid communityId, Guid userId) => ReadOnlyQuery.Where(category => category.CommunityId == communityId &&
        Context.CommunityMemberships.Any(member => member.CommunityId == communityId && member.UserId == userId && member.IsAdministrator));
    public async Task<IReadOnlyList<ExpenseCategoryDetails>> ListAsAdministratorAsync(Guid communityId, Guid userId, PageQuery page, CancellationToken cancellationToken)
    {
        var query = Authorized(communityId, userId);
        if (!string.IsNullOrWhiteSpace(page.Search)) query = query.Where(category => category.Name.Contains(page.Search));
        var ordered = page.Descending ? query.OrderByDescending(category => category.Name) : query.OrderBy(category => category.Name);
        return await ordered.ThenBy(category => category.Id).Skip(page.Offset).Take(page.Limit)
            .Select(category => new ExpenseCategoryDetails(category.Id, category.Name, category.Description, category.Version)).ToListAsync(cancellationToken);
    }
    public Task<ExpenseCategoryDetails?> GetAsAdministratorAsync(Guid communityId, Guid categoryId, Guid userId, CancellationToken cancellationToken) =>
        Authorized(communityId, userId).Where(category => category.Id == categoryId).Select(category => new ExpenseCategoryDetails(category.Id, category.Name, category.Description, category.Version)).SingleOrDefaultAsync(cancellationToken);
    public async Task<IReadOnlyList<ExpenseCategoryHistory>> HistoryAsAdministratorAsync(Guid communityId, Guid categoryId, Guid userId, PageQuery page, CancellationToken cancellationToken) =>
        await (from revision in Context.ExpenseCategoryRevisions.AsNoTracking()
            where revision.CommunityId == communityId && revision.CategoryId == categoryId &&
                Context.CommunityMemberships.Any(member => member.CommunityId == communityId && member.UserId == userId && member.IsAdministrator)
            join actor in Context.Users on revision.ChangedByUserId equals actor.Id
            orderby revision.Version descending
            select new { Revision = revision, Actor = actor.UserName })
            .Skip(page.Offset).Take(page.Limit).Select(row => new ExpenseCategoryHistory(row.Revision.Id, row.Revision.Name,
                row.Revision.Description, row.Revision.Version, row.Revision.Reason, row.Revision.ChangedByUserId, row.Actor, row.Revision.ChangedAt)).ToListAsync(cancellationToken);
    public async Task<ExpenseCategoryWriteStatus> CreateAsAdministratorAsync(ExpenseCategory category, ExpenseCategoryRevision revision, Guid userId, CancellationToken cancellationToken)
    {
        if (category.CommunityId != revision.CommunityId || category.Id != revision.CategoryId || category.Version != 1 || revision.Version != 1 ||
            category.Name != revision.Name || category.Description != revision.Description || revision.ChangedByUserId != userId) throw new ArgumentException("Invalid initial category revision.");
        await using var transaction = await Context.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            var inserted = await Context.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO "ExpenseCategories" ("CommunityId", "Id", "Name", "NormalizedName", "Description", "Version")
                SELECT {category.CommunityId}, {category.Id}, {category.Name}, {category.NormalizedName}, {category.Description}, 1
                WHERE EXISTS (SELECT 1 FROM "CommunityMemberships" WHERE "CommunityId" = {category.CommunityId} AND "UserId" = {userId} AND "IsEnabled" AND "IsAdministrator")
                """, cancellationToken);
            if (inserted == 0) return ExpenseCategoryWriteStatus.NotFound;
            await InsertRevisionAsync(revision, cancellationToken); await transaction.CommitAsync(cancellationToken); return ExpenseCategoryWriteStatus.Updated;
        }
        catch (PostgresException exception) when (IsNameConflict(exception)) { return ExpenseCategoryWriteStatus.DuplicateName; }
    }
    public async Task<ExpenseCategoryWriteStatus> UpdateAsAdministratorAsync(ExpenseCategoryRevision revision, long expectedVersion, Guid userId, CancellationToken cancellationToken)
    {
        if (expectedVersion < 1 || expectedVersion == long.MaxValue || revision.Version != expectedVersion + 1 || revision.ChangedByUserId != userId)
            throw new ArgumentException("Invalid category revision.");
        await using var transaction = await Context.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            var nameKey = ExpenseCategory.NormalizeName(revision.Name);
            var updated = await Context.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE "ExpenseCategories" SET "Name" = {revision.Name}, "NormalizedName" = {nameKey}, "Description" = {revision.Description}, "Version" = {revision.Version}
                WHERE "CommunityId" = {revision.CommunityId} AND "Id" = {revision.CategoryId} AND "Version" = {expectedVersion}
                AND EXISTS (SELECT 1 FROM "CommunityMemberships" WHERE "CommunityId" = {revision.CommunityId} AND "UserId" = {userId} AND "IsEnabled" AND "IsAdministrator")
                AND NOT EXISTS (SELECT 1 FROM "ExpenseCategoryRevisions" WHERE "CommunityId" = {revision.CommunityId} AND "CategoryId" = {revision.CategoryId} AND "ChangedAt" > {revision.ChangedAt})
                """, cancellationToken);
            if (updated > 0) { await InsertRevisionAsync(revision, cancellationToken); await transaction.CommitAsync(cancellationToken); return ExpenseCategoryWriteStatus.Updated; }
        }
        catch (PostgresException exception) when (IsNameConflict(exception)) { return ExpenseCategoryWriteStatus.DuplicateName; }
        return await GetAsAdministratorAsync(revision.CommunityId, revision.CategoryId, userId, cancellationToken) is null ? ExpenseCategoryWriteStatus.NotFound : ExpenseCategoryWriteStatus.Conflict;
    }
    private Task<int> InsertRevisionAsync(ExpenseCategoryRevision revision, CancellationToken cancellationToken) => Context.Database.ExecuteSqlInterpolatedAsync($"""
        INSERT INTO "ExpenseCategoryRevisions" ("CommunityId", "CategoryId", "Id", "Name", "Description", "Version", "Reason", "ChangedByUserId", "ChangedAt")
        VALUES ({revision.CommunityId}, {revision.CategoryId}, {revision.Id}, {revision.Name}, {revision.Description}, {revision.Version}, {revision.Reason}, {revision.ChangedByUserId}, {revision.ChangedAt})
        """, cancellationToken);
    private static bool IsNameConflict(PostgresException exception) => exception.SqlState == PostgresErrorCodes.UniqueViolation && exception.ConstraintName == "IX_ExpenseCategories_CommunityId_NormalizedName";
}
