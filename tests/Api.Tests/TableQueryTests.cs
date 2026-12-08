using ComunitApp.Application.Common;
using ComunitApp.Application.People;
using ComunitApp.Domain.Communities;
using ComunitApp.Domain.People;
using ComunitApp.Domain.Ownerships;
using ComunitApp.Infrastructure.Identity;
using ComunitApp.Infrastructure.Services;
using Xunit;
namespace ComunitApp.Api.Tests;
public sealed class TableQueryTests
{
    [PostgresFact]
    public async Task SortingPrecedesPagingAndLookaheadDoesNotInventAnotherPage()
    {
        await using var fixture=await ContractDatabase.CreateAsync();await using var db=fixture.Context();
        var community=Guid.NewGuid();var user=Guid.NewGuid();db.Users.Add(new ApplicationUser{Id=user});db.Communities.Add(new Community(community,"A","UTC"));db.CommunityMemberships.Add(MembershipFixtures.Create(db, community,user,true));
        var person=new Person(community,Guid.NewGuid(),"Owner",null);db.People.Add(person);
        for(var i=0;i<12;i++) { var property=new Property(community,Guid.NewGuid(),$"Home {i:00}",i%2==0?PropertyKind.Residential:PropertyKind.Commercial);db.Properties.Add(property);db.Ownerships.Add(new Ownership(community,Guid.NewGuid(),property.Id,person.Id,new DateOnly(2020,1,1).AddDays(i),user,DateTimeOffset.UtcNow)); }
        db.People.Add(new Person(community,Guid.NewGuid(),"Zulu","z@example.test"));await db.SaveChangesAsync();
        var properties=new PropertyRepository(db);
        var page=await properties.ListAsync(community,default,new(1,5,null,"name",true,true));Assert.Equal("Home 11",page[0].Name);Assert.Equal(6,page.Count);
        var window=PageWindow<ComunitApp.Application.Properties.PropertyDetails>.From(page,1,5);Assert.True(window.HasNext);Assert.Equal(5,window.Items.Count);
        var second=await properties.ListAsync(community,default,new(2,5,null,"name",true,true));Assert.Equal("Home 06",second[0].Name);
        var last=await properties.ListAsync(community,default,new(3,5,null,"name",true,true));Assert.False(PageWindow<ComunitApp.Application.Properties.PropertyDetails>.From(last,3,5).HasNext);
        var people=await new PersonRepository(db).ListAsAdministratorAsync(community,user,new(1,1,null,"name",true,true),default);Assert.Equal("Zulu",people[0].Name);
        var reader=(IPersonOwnershipReader)new OwnershipRepository(db);
        var owned=await reader.ListAsAdministratorAsync(community,person.Id,user,new(1,3,null,"validFrom",true),default);Assert.Equal(new DateOnly(2020,1,12),owned[0].ValidFrom);
        var ascending=await reader.ListAsAdministratorAsync(community,person.Id,user,new(1,3,null,"validFrom",false),default);Assert.Equal(new DateOnly(2020,1,1),ascending[0].ValidFrom);
        Assert.False(new PageQueryValidator("name").Validate(new PageQuery(1,50,null,"sql injection")).IsValid);
    }
}
