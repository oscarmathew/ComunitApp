using ComunitApp.Application.Common;
using ComunitApp.Domain.Coefficients;
using ComunitApp.Domain.Communities;
using ComunitApp.Infrastructure.Identity;
using ComunitApp.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Xunit;
namespace ComunitApp.Api.Tests;
public sealed class CoefficientReviewReaderTests
{
    [PostgresFact]
    public async Task ReviewScopesTotalsAndPagesWithoutLosingLargeWeightPrecision()
    {
        await using var fixture=await ContractDatabase.CreateAsync();await using var db=fixture.Context();var user=Guid.NewGuid();var member=Guid.NewGuid();var community=Guid.NewGuid();var other=Guid.NewGuid();var now=DateTimeOffset.UtcNow;
        db.Users.AddRange(new ApplicationUser{Id=user},new ApplicationUser{Id=member});db.Communities.AddRange(new Community(community,"A","UTC"),new Community(other,"B","UTC"));
        db.CommunityMemberships.AddRange(MembershipFixtures.Create(db, community,user,true),MembershipFixtures.Create(db, other,user,true),MembershipFixtures.Create(db, community,member));
        var properties=Enumerable.Range(1,8).Select(i=>new Property(community,Guid.NewGuid(),$"Finca {i:00}",PropertyKind.Residential)).ToArray();db.Properties.AddRange(properties);await db.SaveChangesAsync();var reader=new CoefficientReviewReader(db);
        var initial=await reader.ReadAsAdministratorAsync(community,user,new(),false,default);Assert.Equal(0,initial!.PolicyVersion);Assert.Equal(8,initial.PendingCount);Assert.Equal("0",initial.Total);
        Assert.Null(await reader.ReadAsAdministratorAsync(community,member,new(),false,default));Assert.Null(await reader.ReadAsAdministratorAsync(Guid.NewGuid(),user,new(),false,default));
        var empty=await reader.ReadAsAdministratorAsync(other,user,new(),false,default);Assert.Equal(0,empty!.PropertyCount);Assert.Empty(empty.Rows);
        var policy=new CoefficientPolicyRevision(community,Guid.NewGuid(),1,CoefficientModel.Percentage,"Setup",user,now);db.CoefficientPolicyRevisions.Add(policy);
        for(var i=0;i<properties.Length;i++)db.PropertyCoefficientRevisions.Add(new(community,properties[i].Id,Guid.NewGuid(),policy.Id,1,i<2?50:0,CoefficientModel.Percentage,"Initial",user,now));await db.SaveChangesAsync();
        var full=await reader.ReadAsAdministratorAsync(community,user,new(1,2,null,"value",true,true),false,default);Assert.Equal(8,full!.PropertyCount);Assert.Equal(0,full.PendingCount);Assert.Equal("100.000000",full.Total);Assert.Equal(3,full.Rows.Count);Assert.Equal("50",full.Rows[0].Value);
        var filtered=await reader.ReadAsAdministratorAsync(community,user,new(1,2,"Finca 01"),false,default);Assert.Single(filtered!.Rows);Assert.Equal(8,filtered.PropertyCount);Assert.Equal(full.Total,filtered.Total);
        Assert.Empty((await reader.ReadAsAdministratorAsync(community,user,new(),true,default))!.Rows);
        db.PropertyCoefficientRevisions.Add(new(community,properties[0].Id,Guid.NewGuid(),policy.Id,2,49.999999m,CoefficientModel.Percentage,"Correction",user,now.AddSeconds(1)));await db.SaveChangesAsync();
        Assert.Equal("99.999999",(await reader.ReadAsAdministratorAsync(community,user,new(),false,default))!.Total);
        var weights=new CoefficientPolicyRevision(community,Guid.NewGuid(),2,CoefficientModel.RelativeWeight,"Switch",user,now.AddSeconds(2));db.CoefficientPolicyRevisions.Add(weights);await db.SaveChangesAsync();
        var pending=await reader.ReadAsAdministratorAsync(community,user,new(1,2,null,"name",false,true),true,default);Assert.Equal(8,pending!.PendingCount);Assert.Equal("0",pending.Total);Assert.Equal(3,pending.Rows.Count);Assert.All(pending.Rows,r=>Assert.Null(r.Value));
        for(var i=0;i<properties.Length;i++)db.PropertyCoefficientRevisions.Add(new(community,properties[i].Id,Guid.NewGuid(),weights.Id,i==0?3:2,PropertyCoefficientRevision.MaximumValue,CoefficientModel.RelativeWeight,"Exact weight",user,now.AddSeconds(3)));await db.SaveChangesAsync();
        var large=await reader.ReadAsAdministratorAsync(community,user,new(1,3,null,"name",false,true),false,default);Assert.Equal("79999999999999999999999.999992",large!.Total);Assert.Equal(0,large.PendingCount);Assert.All(large.Rows,r=>Assert.Equal("9999999999999999999999.999999",r.Value));
        var second=await reader.ReadAsAdministratorAsync(community,user,new(2,3,null,"name",false,true),false,default);Assert.DoesNotContain(second!.Rows.Take(3),r=>large.Rows.Take(3).Any(first=>first.Id==r.Id));
        await db.CommunityMemberships.Where(m=>m.CommunityId==community&&m.UserId==user).ExecuteUpdateAsync(set=>set.SetProperty(m=>m.IsAdministrator,false));Assert.Null(await reader.ReadAsAdministratorAsync(community,user,new(),false,default));
    }
}
