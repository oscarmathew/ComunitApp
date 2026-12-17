using ComunitApp.Application.Common;
using ComunitApp.Application.Finance;
using ComunitApp.Domain.Banking;
using ComunitApp.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Npgsql;
namespace ComunitApp.Infrastructure.Finance;
public sealed class BankAccountRepository(CommunityDbContext db) : BaseRepository<BankAccount>(db), IBankAccountRepository
{
    private IQueryable<BankAccount> Authorized(Guid community,Guid user)=>ReadOnlyQuery.Where(a=>a.CommunityId==community&&Context.CanAdminister(community, user));
    public async Task<IReadOnlyList<AccountDetails>> ListAsync(Guid community,Guid user,PageQuery page,CancellationToken ct)
    {
        var query=Authorized(community,user);if(!string.IsNullOrWhiteSpace(page.Search))query=query.Where(a=>a.Name.Contains(page.Search));
        var ordered=page.Descending?query.OrderByDescending(a=>a.Name):query.OrderBy(a=>a.Name);
        return await ordered.ThenBy(a=>a.Id).Skip(page.Offset).Take(page.Limit).Select(a=>new AccountDetails(a.Id,a.Name,a.Currency,a.IsPreferred)).ToListAsync(ct);
    }
    public Task<AccountDetails?> GetAsync(Guid community,Guid account,Guid user,CancellationToken ct)=>Authorized(community,user).Where(a=>a.Id==account).Select(a=>new AccountDetails(a.Id,a.Name,a.Currency,a.IsPreferred)).SingleOrDefaultAsync(ct);
    public async Task<FinancialWrite<AccountDetails>> SetPreferredAsync(Guid community,Guid account,Guid user,bool preferred,CancellationToken ct)
    {
        await using var tx=await Context.Database.BeginTransactionAsync(ct);await FinancialPersistence.LockAsync(Context,community,ct);
        var target=Authorized(community,user).Where(a=>a.Id==account);
        if(!await target.AnyAsync(ct))return new(FinancialWriteStatus.NotFound);
        // Demote first so the partial unique index never sees two preferred accounts.
        if(preferred)await Authorized(community,user).Where(a=>a.IsPreferred&&a.Id!=account).ExecuteUpdateAsync(u=>u.SetProperty(a=>a.IsPreferred,false),ct);
        await target.Where(a=>a.IsPreferred!=preferred).ExecuteUpdateAsync(u=>u.SetProperty(a=>a.IsPreferred,preferred),ct);
        var result=await target.Select(a=>new AccountDetails(a.Id,a.Name,a.Currency,a.IsPreferred)).SingleAsync(ct);
        await tx.CommitAsync(ct);return new(FinancialWriteStatus.Written,result);
    }
    public async Task<FinancialWrite<AccountDetails>> CreateAsync(BankAccount account,CancellationToken ct)
    {
        await using var tx=await Context.Database.BeginTransactionAsync(ct);await FinancialPersistence.LockAsync(Context,account.CommunityId,ct);
        var old=await Authorized(account.CommunityId,account.CreatedByUserId).SingleOrDefaultAsync(a=>a.Id==account.Id,ct);
        if(old is not null)return old.Name==account.Name&&old.CreatedByUserId==account.CreatedByUserId?new(FinancialWriteStatus.Existing,new(old.Id,old.Name,old.Currency,old.IsPreferred)):new(FinancialWriteStatus.Conflict);
        try {
            var inserted=await Context.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO "BankAccounts" ("CommunityId","Id","Name","NormalizedName","Currency","CreatedByUserId","CreatedAt")
                SELECT {account.CommunityId},{account.Id},{account.Name},{account.NormalizedName},{account.Currency},{account.CreatedByUserId},{account.CreatedAt}
                WHERE comunitapp_can_administer({account.CommunityId}, {account.CreatedByUserId})
                """,ct);
            if(inserted==0)return new(FinancialWriteStatus.NotFound);
            await tx.CommitAsync(ct);return new(FinancialWriteStatus.Written,new(account.Id,account.Name,account.Currency));
        } catch(PostgresException e)when(e.SqlState==PostgresErrorCodes.UniqueViolation&&e.ConstraintName=="IX_BankAccounts_CommunityId_NormalizedName"){return new(FinancialWriteStatus.DuplicateName);}
    }
}
