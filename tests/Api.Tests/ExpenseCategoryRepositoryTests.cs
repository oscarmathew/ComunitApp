using ComunitApp.Application.Common;
using ComunitApp.Application.Expenses;
using ComunitApp.Domain.Communities;
using ComunitApp.Domain.Expenses;
using ComunitApp.Infrastructure.Identity;
using ComunitApp.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using Xunit;
namespace ComunitApp.Api.Tests;
public sealed class ExpenseCategoryRepositoryTests
{
    [PostgresFact]
    public async Task CategoriesAreScopedAndAuditedWithAtomicUniqueVersionedWrites()
    {
        await using var fixture=await ContractDatabase.CreateAsync();await using var db=fixture.Context();var user=Guid.NewGuid();var member=Guid.NewGuid();var community=Guid.NewGuid();var other=Guid.NewGuid();var now=DateTimeOffset.UtcNow;
        db.Users.AddRange(new ApplicationUser{Id=user,UserName="admin"},new ApplicationUser{Id=member});db.Communities.AddRange(new Community(community,"A","UTC"),new Community(other,"B","UTC"));db.CommunityMemberships.AddRange(MembershipFixtures.Create(db, community,user,true),MembershipFixtures.Create(db, other,user,true),MembershipFixtures.Create(db, community,member));await db.SaveChangesAsync();var repository=new ExpenseCategoryRepository(db);
        var category=new ExpenseCategory(community,Guid.NewGuid(),"Aigua","Inicial");var initial=new ExpenseCategoryRevision(community,category.Id,Guid.NewGuid(),1,category.Name,category.Description,"Alta",user,now);
        Assert.Equal(ExpenseCategoryWriteStatus.Updated,await repository.CreateAsAdministratorAsync(category,initial,user,default));
        var denied=new ExpenseCategory(community,Guid.NewGuid(),"Denied",null);Assert.Equal(ExpenseCategoryWriteStatus.NotFound,await repository.CreateAsAdministratorAsync(denied,new(community,denied.Id,Guid.NewGuid(),1,denied.Name,null,"Denied",member,now),member,default));
        var duplicate=new ExpenseCategory(community,Guid.NewGuid()," aigua ",null);Assert.Equal(ExpenseCategoryWriteStatus.DuplicateName,await repository.CreateAsAdministratorAsync(duplicate,new(community,duplicate.Id,Guid.NewGuid(),1,duplicate.Name,null,"Duplicate",user,now),user,default));
        Assert.Equal(1,await db.ExpenseCategories.CountAsync());Assert.Equal(1,await db.ExpenseCategoryRevisions.CountAsync());
        await AuditAssertions.AssertAppendOnlyAsync(db.ExpenseCategoryRevisions);
        var foreign=new ExpenseCategory(other,Guid.NewGuid(),"Aigua",null);Assert.Equal(ExpenseCategoryWriteStatus.Updated,await repository.CreateAsAdministratorAsync(foreign,new(other,foreign.Id,Guid.NewGuid(),1,foreign.Name,null,"Other community",user,now),user,default));
        Assert.Null(await repository.GetAsAdministratorAsync(other,category.Id,user,default));Assert.Null(await repository.GetAsAdministratorAsync(community,category.Id,member,default));Assert.Empty(await repository.ListAsAdministratorAsync(community,member,new(),default));
        async Task<ExpenseCategoryWriteStatus> Change(string name){await using var connection=fixture.Context();return await new ExpenseCategoryRepository(connection).UpdateAsAdministratorAsync(new(community,category.Id,Guid.NewGuid(),2,name,"Canvi","Rename",user,now.AddSeconds(1)),1,user,default);}
        var results=await Task.WhenAll(Change("Gas"),Change("Electricitat"));Assert.Single(results,r=>r==ExpenseCategoryWriteStatus.Updated);Assert.Single(results,r=>r==ExpenseCategoryWriteStatus.Conflict);
        var current=(await repository.GetAsAdministratorAsync(community,category.Id,user,default))!;Assert.Equal(2,current.Version);var history=await repository.HistoryAsAdministratorAsync(community,category.Id,user,new(),default);Assert.Equal(2,history.Count);Assert.Equal("Aigua",history[1].Name);Assert.Equal("Inicial",history[1].Description);Assert.Equal(user,history[0].ChangedByUserId);
        var second=new ExpenseCategory(community,Guid.NewGuid(),"Manteniment",null);await repository.CreateAsAdministratorAsync(second,new(community,second.Id,Guid.NewGuid(),1,second.Name,null,"Second",user,now),user,default);
        Assert.Equal(ExpenseCategoryWriteStatus.DuplicateName,await repository.UpdateAsAdministratorAsync(new(community,category.Id,Guid.NewGuid(),3,"MANTENIMENT",null,"Duplicate rename",user,now.AddSeconds(2)),2,user,default));Assert.Equal(current,(await repository.GetAsAdministratorAsync(community,category.Id,user,default))!);Assert.Equal(2,(await repository.HistoryAsAdministratorAsync(community,category.Id,user,new(),default)).Count);
        // Force audit insertion to fail after UPDATE: the original category must survive unchanged.
        var failure=await Assert.ThrowsAsync<PostgresException>(()=>repository.UpdateAsAdministratorAsync(new(community,category.Id,initial.Id,3,"Invalid audit",null,"Rollback",user,now.AddSeconds(2)),2,user,default));Assert.Equal(PostgresErrorCodes.UniqueViolation,failure.SqlState);Assert.Equal(current,(await repository.GetAsAdministratorAsync(community,category.Id,user,default))!);
        Assert.Equal(ExpenseCategoryWriteStatus.Conflict,await repository.UpdateAsAdministratorAsync(new(community,category.Id,Guid.NewGuid(),3,"Clock backwards",null,"Clock",user,now.AddSeconds(-1)),2,user,default));
        var page=await repository.ListAsAdministratorAsync(community,user,new(1,1,null,"name",true,true),default);Assert.Equal(2,page.Count);Assert.Single(await repository.ListAsAdministratorAsync(community,user,new(1,50,"Manteniment"),default));
        db.ExpenseCategoryRevisions.Add(new(other,category.Id,Guid.NewGuid(),1,"Cross tenant",null,"Denied",user,now));var cross=await Assert.ThrowsAsync<DbUpdateException>(()=>db.SaveChangesAsync());Assert.Equal(PostgresErrorCodes.ForeignKeyViolation,((PostgresException)cross.InnerException!).SqlState);db.ChangeTracker.Clear();
        await db.CommunityMemberships.Where(m=>m.CommunityId==community&&m.UserId==user).ExecuteUpdateAsync(set=>set.SetProperty(m=>m.IsAdministrator,false));Assert.Equal(ExpenseCategoryWriteStatus.NotFound,await repository.UpdateAsAdministratorAsync(new(community,category.Id,Guid.NewGuid(),3,"Denied",null,"Denied",user,now.AddSeconds(3)),2,user,default));Assert.Empty(await repository.HistoryAsAdministratorAsync(community,category.Id,user,new(),default));
        var previous=(await db.Database.GetAppliedMigrationsAsync()).TakeWhile(id=>!id.EndsWith("_ExpenseCategories")).Last();var rollback=await Assert.ThrowsAsync<PostgresException>(()=>db.GetService<IMigrator>().MigrateAsync(previous));Assert.Contains("history must be preserved",rollback.MessageText);Assert.Equal(4,await db.ExpenseCategoryRevisions.CountAsync());
    }
}
