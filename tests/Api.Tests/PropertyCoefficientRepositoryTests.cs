using ComunitApp.Application.Common;
using ComunitApp.Application.Coefficients;
using ComunitApp.Domain.Coefficients;
using ComunitApp.Domain.Communities;
using ComunitApp.Infrastructure.Identity;
using ComunitApp.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using Xunit;

namespace ComunitApp.Api.Tests;
public sealed class PropertyCoefficientRepositoryTests
{
    [PostgresFact]
    public async Task ValuesAreExactScopedVersionedAndBoundToTheCurrentPolicy()
    {
        await using var fixture=await ContractDatabase.CreateAsync();await using var db=fixture.Context();
        var community=Guid.NewGuid();var other=Guid.NewGuid();var user=Guid.NewGuid();var member=Guid.NewGuid();var property=Guid.NewGuid();var foreign=Guid.NewGuid();
        var now=DateTimeOffset.UtcNow;var policy=new CoefficientPolicyRevision(community,Guid.NewGuid(),1,CoefficientModel.Percentage,"Setup",user,now);
        var foreignPolicy=new CoefficientPolicyRevision(other,Guid.NewGuid(),1,CoefficientModel.Percentage,"Other",user,now);
        db.Users.AddRange(new ApplicationUser{Id=user,UserName="admin"},new ApplicationUser{Id=member});
        db.Communities.AddRange(new Community(community,"A","UTC"),new Community(other,"B","UTC"));
        db.CommunityMemberships.AddRange(MembershipFixtures.Create(db, community,user,true),MembershipFixtures.Create(db, other,user,true),MembershipFixtures.Create(db, community,member));
        db.Properties.AddRange(new Property(community,property,"Home",PropertyKind.Residential),new Property(other,foreign,"Local",PropertyKind.Commercial));
        db.CoefficientPolicyRevisions.AddRange(policy,foreignPolicy);await db.SaveChangesAsync();var repository=new PropertyCoefficientRepository(db);
        Assert.Null(await repository.GetAsAdministratorAsync(community,property,member,default));Assert.Null(await repository.GetAsAdministratorAsync(community,foreign,user,default));
        Assert.Null((await repository.GetAsAdministratorAsync(community,property,user,default))!.Value);
        PropertyCoefficientRevision Revision(long version,decimal value,Guid? policyId=null,CoefficientModel model=CoefficientModel.Percentage)=>new(community,property,Guid.NewGuid(),policyId??policy.Id,version,value,model,"Reason",user,now.AddMinutes(version));
        Assert.Equal(WriteStatus.Updated,await repository.AppendAsAdministratorAsync(Revision(1,12.123456m),0,user,default));
        Assert.Equal(12.123456m,(await repository.GetAsAdministratorAsync(community,property,user,default))!.Value);
        async Task<WriteStatus> Change(decimal value) { await using var connection=fixture.Context();return await new PropertyCoefficientRepository(connection).AppendAsAdministratorAsync(Revision(2,value),1,user,default); }
        var results=await Task.WhenAll(Change(0),Change(20));Assert.Single(results,r=>r==WriteStatus.Updated);Assert.Single(results,r=>r==WriteStatus.Conflict);
        Assert.Equal(WriteStatus.Conflict,await repository.AppendAsAdministratorAsync(Revision(3,10,foreignPolicy.Id),2,user,default));
        // Composite FKs reject linking a value to another tenant's property or policy even outside the port.
        db.PropertyCoefficientRevisions.Add(new(community,foreign,Guid.NewGuid(),policy.Id,1,1,CoefficientModel.Percentage,"Invalid tenant",user,now));
        var cross=await Assert.ThrowsAsync<DbUpdateException>(()=>db.SaveChangesAsync());Assert.Equal(PostgresErrorCodes.ForeignKeyViolation,((PostgresException)cross.InnerException!).SqlState);db.ChangeTracker.Clear();
        var newPolicy=new CoefficientPolicyRevision(community,Guid.NewGuid(),2,CoefficientModel.RelativeWeight,"Switch",user,now.AddMinutes(3));
        Assert.Equal(WriteStatus.Updated,await new CoefficientPolicyRepository(db).AppendAsAdministratorAsync(newPolicy,1,user,default));
        Assert.Equal(WriteStatus.Conflict,await repository.AppendAsAdministratorAsync(Revision(3,30),2,user,default));
        Assert.Equal(WriteStatus.Updated,await repository.AppendAsAdministratorAsync(new(community,property,Guid.NewGuid(),newPolicy.Id,3,PropertyCoefficientRevision.MaximumValue,CoefficientModel.RelativeWeight,"New model",user,now.AddMinutes(4)),2,user,default));
        var history=await repository.HistoryAsAdministratorAsync(community,property,user,new(),default);Assert.Equal(3,history.Count);
        await AuditAssertions.AssertAppendOnlyAsync(db.PropertyCoefficientRevisions);
        Assert.Equal("9999999999999999999999.999999",history[0].Value);Assert.Equal("Percentage",history[2].Model);Assert.Equal("12.123456",history[2].Value);Assert.Equal(user,history[2].ChangedByUserId);
        Assert.Single(await repository.HistoryAsAdministratorAsync(community,property,user,new(2,1),default));Assert.Empty(await repository.HistoryAsAdministratorAsync(community,property,member,new(),default));
        await db.CommunityMemberships.Where(m=>m.CommunityId==community&&m.UserId==user).ExecuteUpdateAsync(set=>set.SetProperty(m=>m.IsAdministrator,false));
        Assert.Equal(WriteStatus.NotFound,await repository.AppendAsAdministratorAsync(new(community,property,Guid.NewGuid(),newPolicy.Id,4,0,CoefficientModel.RelativeWeight,"Denied",user,now.AddMinutes(5)),3,user,default));
        var rollback=await Assert.ThrowsAsync<PostgresException>(()=>db.GetService<IMigrator>().MigrateAsync("20261206200211_CoefficientPolicy"));Assert.Contains("history must be preserved",rollback.MessageText);
        Assert.Equal(3,await db.PropertyCoefficientRevisions.CountAsync());
    }
}
