using ComunitApp.Application.Common;
using ComunitApp.Application.Finance;
using ComunitApp.Domain.Banking;
using ComunitApp.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Npgsql;
namespace ComunitApp.Infrastructure.Finance;
public sealed class BankAccountRepository(CommunityDbContext db) : BaseRepository<BankAccount>(db), IBankAccountRepository
{
    private IQueryable<BankAccount> Authorized(Guid community,Guid user)=>ReadOnlyQuery.Where(a=>a.CommunityId==community&&Context.CommunityMemberships.Any(m=>m.CommunityId==community&&m.UserId==user&&m.IsAdministrator));
    public async Task<IReadOnlyList<AccountDetails>> ListAsync(Guid community,Guid user,PageQuery page,CancellationToken ct)
    {
        var query=Authorized(community,user);if(!string.IsNullOrWhiteSpace(page.Search))query=query.Where(a=>a.Name.Contains(page.Search));
        var ordered=page.Descending?query.OrderByDescending(a=>a.Name):query.OrderBy(a=>a.Name);
        return await ordered.ThenBy(a=>a.Id).Skip(page.Offset).Take(page.Limit).Select(a=>new AccountDetails(a.Id,a.Name,a.Currency)).ToListAsync(ct);
    }
    public Task<AccountDetails?> GetAsync(Guid community,Guid account,Guid user,CancellationToken ct)=>Authorized(community,user).Where(a=>a.Id==account).Select(a=>new AccountDetails(a.Id,a.Name,a.Currency)).SingleOrDefaultAsync(ct);
    public async Task<FinancialWrite<AccountDetails>> CreateAsync(BankAccount account,CancellationToken ct)
    {
        await using var tx=await Context.Database.BeginTransactionAsync(ct);await FinancialPersistence.LockAsync(Context,account.CommunityId,ct);
        var old=await Authorized(account.CommunityId,account.CreatedByUserId).SingleOrDefaultAsync(a=>a.Id==account.Id,ct);
        if(old is not null)return old.Name==account.Name&&old.CreatedByUserId==account.CreatedByUserId?new(FinancialWriteStatus.Existing,new(old.Id,old.Name,old.Currency)):new(FinancialWriteStatus.Conflict);
        try {
            var inserted=await Context.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO "BankAccounts" ("CommunityId","Id","Name","NormalizedName","Currency","CreatedByUserId","CreatedAt")
                SELECT {account.CommunityId},{account.Id},{account.Name},{account.NormalizedName},{account.Currency},{account.CreatedByUserId},{account.CreatedAt}
                WHERE EXISTS(SELECT 1 FROM "CommunityMemberships" WHERE "CommunityId"={account.CommunityId} AND "UserId"={account.CreatedByUserId} AND "IsEnabled" AND "IsAdministrator")
                """,ct);
            if(inserted==0)return new(FinancialWriteStatus.NotFound);
            await tx.CommitAsync(ct);return new(FinancialWriteStatus.Written,new(account.Id,account.Name,account.Currency));
        } catch(PostgresException e)when(e.SqlState==PostgresErrorCodes.UniqueViolation&&e.ConstraintName=="IX_BankAccounts_CommunityId_NormalizedName"){return new(FinancialWriteStatus.DuplicateName);}
    }
}
