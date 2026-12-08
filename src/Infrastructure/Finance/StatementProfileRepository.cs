using System.Text.Json;
using ComunitApp.Application.Banking;
using ComunitApp.Application.Common;
using ComunitApp.Application.Finance;
using ComunitApp.Domain.Banking;
using ComunitApp.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ComunitApp.Infrastructure.Finance;

internal static class StatementProfilePersistence
{
    public static string Serialize(CsvStatementLayout layout) => JsonSerializer.Serialize(layout);
    public static CsvStatementLayout Deserialize(string json) => JsonSerializer.Deserialize<CsvStatementLayout>(json)!;
}

public sealed class StatementProfileRepository(CommunityDbContext db)
    : BaseRepository<StatementImportProfile>(db), IStatementProfileRepository
{
    private IQueryable<StatementImportProfile> Authorized(Guid community, Guid user) => ReadOnlyQuery.Where(p =>
        p.CommunityId == community && Context.CommunityMemberships.Any(m =>
            m.CommunityId == community && m.UserId == user && m.IsAdministrator));

    public async Task<IReadOnlyList<StatementProfileSummary>> ListAsync(Guid community, Guid account, Guid user, PageQuery page, CancellationToken ct)
    {
        var query = Authorized(community, user).Where(p => p.AccountId == account);
        if (!string.IsNullOrWhiteSpace(page.Search)) query = query.Where(p => p.Name.Contains(page.Search));
        var ordered = page.Descending ? query.OrderByDescending(p => p.Name) : query.OrderBy(p => p.Name);
        return await ordered.ThenBy(p => p.Id).Skip(page.Offset).Take(page.Limit)
            .Select(p => new StatementProfileSummary(p.Id, p.Name)).ToListAsync(ct);
    }
    public async Task<StatementProfileDetails?> GetAsync(Guid community, Guid account, Guid id, Guid user, CancellationToken ct)
    {
        var entity = await Authorized(community, user).SingleOrDefaultAsync(p => p.AccountId == account && p.Id == id, ct);
        return entity is null ? null : Details(entity);
    }
    public async Task<FinancialWrite<StatementProfileDetails>> CreateAsync(StatementImportProfile profile, CancellationToken ct)
    {
        await using var tx = await Context.Database.BeginTransactionAsync(ct);
        await FinancialPersistence.LockAsync(Context, profile.CommunityId, ct);
        // Re-read authorization inside the write transaction, including idempotent retries.
        var allowed = await Context.BankAccounts.AnyAsync(a => a.CommunityId == profile.CommunityId && a.Id == profile.AccountId &&
            Context.CommunityMemberships.Any(m => m.CommunityId == profile.CommunityId && m.UserId == profile.CreatedByUserId && m.IsAdministrator), ct);
        if (!allowed) return new(FinancialWriteStatus.NotFound);
        var old = await Authorized(profile.CommunityId, profile.CreatedByUserId).SingleOrDefaultAsync(p => p.Id == profile.Id, ct);
        if (old is not null)
            return old.AccountId == profile.AccountId && old.Name == profile.Name && old.Layout == profile.Layout && old.CreatedByUserId == profile.CreatedByUserId
                ? new(FinancialWriteStatus.Existing, Details(old)) : new(FinancialWriteStatus.Conflict);
        var json = StatementProfilePersistence.Serialize(profile.Layout);
        try
        {
            var inserted = await Context.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO "StatementImportProfiles" ("CommunityId", "AccountId", "Id", "Name", "NormalizedName", "Layout", "FormatVersion", "Currency", "CreatedByUserId", "CreatedAt")
                SELECT {profile.CommunityId}, {profile.AccountId}, {profile.Id}, {profile.Name}, {profile.NormalizedName}, CAST({json} AS jsonb), {profile.FormatVersion}, {profile.Currency}, {profile.CreatedByUserId}, {profile.CreatedAt}
                WHERE EXISTS(SELECT 1 FROM "BankAccounts" a WHERE a."CommunityId"={profile.CommunityId} AND a."Id"={profile.AccountId})
                AND EXISTS(SELECT 1 FROM "CommunityMemberships" WHERE "CommunityId"={profile.CommunityId} AND "UserId"={profile.CreatedByUserId} AND "IsEnabled" AND "IsAdministrator")
                """, ct);
            if (inserted == 0) return new(FinancialWriteStatus.NotFound);
            await tx.CommitAsync(ct);
            return new(FinancialWriteStatus.Written, Details(profile));
        }
        catch (PostgresException error) when (error.SqlState == PostgresErrorCodes.UniqueViolation &&
            error.ConstraintName == "IX_StatementImportProfiles_CommunityId_AccountId_NormalizedName")
        {
            return new(FinancialWriteStatus.DuplicateName);
        }
    }
    private static StatementProfileDetails Details(StatementImportProfile p) => new(p.Id, p.Name,
        StatementMapping.FromLayout(p.Layout), p.Currency, p.FormatVersion, p.CreatedByUserId, p.CreatedAt);
}
