using ComunitApp.Application.Common;
using ComunitApp.Application.Identity;
using ComunitApp.Domain.Communities;
using ComunitApp.Domain.Governance;
using ComunitApp.Domain.Ownerships;
using ComunitApp.Domain.People;
using ComunitApp.Infrastructure.Identity;
using ComunitApp.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using Xunit;
namespace ComunitApp.Api.Tests;
public sealed class ArchiveConsistencyTests
{
    private static readonly DateTimeOffset At=new(2026,12,10,3,0,0,TimeSpan.Zero);
    [PostgresFact]
    public async Task ArchivedPeopleCannotBeInvitedAssignedToBoardsOrReactivatedUntilRestored()
    {
        await using var fixture=await ContractDatabase.CreateAsync();await using var db=fixture.Context();
        var community=Guid.NewGuid();var admin=Guid.NewGuid();var member=Guid.NewGuid();var person=Guid.NewGuid();var invited=Guid.NewGuid();
        db.Users.AddRange(new ApplicationUser{Id=admin},new ApplicationUser{Id=member});db.Communities.Add(new Community(community,"A","UTC"));
        db.People.AddRange(new Person(community,person,"Disabled member",null),new Person(community,invited,"Invited offline",null));
        db.CommunityMemberships.AddRange(MembershipFixtures.Create(db,community,admin,true),new CommunityMembership(community,member,person));await db.SaveChangesAsync();
        var users=new CommunityUserRepository(db);var people=new PersonRepository(db);var invitations=new InvitationRepository(db);
        Assert.Equal(WriteStatus.Updated,await users.ChangeAsync(community,person,admin,new(1,false,null,"Disable before archive"),At,default));
        var invitation=new CommunityInvitation(Guid.NewGuid(),community,admin,invited,"offline@example.test",new string('A',64),At.AddDays(3));
        Assert.True(await invitations.AddAsAdministratorAsync(invitation,At,default));
        Assert.Equal(ArchiveStatus.Updated,await people.SetArchivedAsAdministratorAsync(community,invited,admin,true,new(1,"Archived"),At,default));
        Assert.Null(await invitations.FindEligibleAsync(invitation.TokenHash,At,default));
        Assert.False(await invitations.AddAsAdministratorAsync(new(Guid.NewGuid(),community,admin,invited,"offline@example.test",new string('B',64),At.AddDays(3)),At,default));
        Assert.Equal(ArchiveStatus.Updated,await people.SetArchivedAsAdministratorAsync(community,person,admin,true,new(1,"Archived"),At,default));
        Assert.Equal(WriteStatus.Conflict,await users.ChangeAsync(community,person,admin,new(2,true,null,"Cannot activate archived person"),At,default));
        var id=Guid.NewGuid();var board=new BoardRevision(community,id,1,true,new(2026,12,10),admin,At,"Cannot appoint archived person",[new(community,id,BoardSeat.PresidentRoleId,"President",invited)]);
        Assert.Equal(WriteStatus.NotFound,await new BoardRepository(db).AppendAsync(board,0,default));
        Assert.Equal(ArchiveStatus.Updated,await people.SetArchivedAsAdministratorAsync(community,person,admin,false,new(2,"Restored"),At,default));
        Assert.Equal(WriteStatus.Updated,await users.ChangeAsync(community,person,admin,new(2,true,null,"Now active"),At,default));
        Assert.Equal(ArchiveStatus.Updated,await people.SetArchivedAsAdministratorAsync(community,invited,admin,false,new(2,"Restored"),At,default));
        Assert.NotNull(await invitations.FindEligibleAsync(invitation.TokenHash,At,default));
        Assert.Equal(2,await db.Users.CountAsync());Assert.Empty(await db.BoardRevisions.ToListAsync());
        await Assert.ThrowsAsync<PostgresException>(()=>db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM \"ArchiveAudits\" WHERE \"CommunityId\"={community}"));
        await Assert.ThrowsAsync<PostgresException>(()=>db.GetService<IMigrator>().MigrateAsync("20261209112134_GlobalAdministratorsAdministerAllCommunities"));
    }
    [PostgresFact]
    public async Task ArchiveDatesUseTheCommunityCalendarInsteadOfUtc()
    {
        await using var fixture=await ContractDatabase.CreateAsync();await using var db=fixture.Context();var admin=Guid.NewGuid();db.Users.Add(new ApplicationUser{Id=admin});
        foreach(var entry in new[]{(Zone:"Pacific/Honolulu",Allowed:false),(Zone:"Europe/Madrid",Allowed:true)})
        {
            var community=Guid.NewGuid();var person=Guid.NewGuid();var property=Guid.NewGuid();var instant=entry.Allowed?new DateTimeOffset(2026,12,9,23,30,0,TimeSpan.Zero):At;
            db.Communities.Add(new Community(community,entry.Zone,entry.Zone));db.CommunityMemberships.Add(MembershipFixtures.Create(db,community,admin,true));db.People.Add(new Person(community,person,"Historic owner",null));db.Properties.Add(new Property(community,property,"Historic home",PropertyKind.Residential));
            var ownership = new Ownership(community,Guid.NewGuid(),property,person,new(2026,1,1),admin,instant);
            ownership.End(new(2026,12,9),admin,instant); db.Ownerships.Add(ownership); await db.SaveChangesAsync();
            var expected=entry.Allowed?ArchiveStatus.Updated:ArchiveStatus.InUse;
            Assert.Equal(expected,await new PropertyRepository(db).SetArchivedAsAdministratorAsync(community,property,admin,true,new(1,"Civil date boundary"),instant,default));
            Assert.Equal(expected,await new PersonRepository(db).SetArchivedAsAdministratorAsync(community,person,admin,true,new(1,"Civil date boundary"),instant,default));
        }
    }
    [PostgresFact]
    public async Task ConcurrentArchivingAndOwnershipCreationCannotLeaveAnArchivedPropertyInUse()
    {
        await using var fixture=await ContractDatabase.CreateAsync();var community=Guid.NewGuid();var admin=Guid.NewGuid();var person=Guid.NewGuid();var property=Guid.NewGuid();
        await using(var seed=fixture.Context()){seed.Users.Add(new ApplicationUser{Id=admin});seed.Communities.Add(new Community(community,"A","UTC"));seed.CommunityMemberships.Add(MembershipFixtures.Create(seed,community,admin,true));seed.People.Add(new Person(community,person,"Owner",null));seed.Properties.Add(new Property(community,property,"Home",PropertyKind.Residential));await seed.SaveChangesAsync();}
        async Task<ArchiveStatus> Archive(){await using var db=fixture.Context();return await new PropertyRepository(db).SetArchivedAsAdministratorAsync(community,property,admin,true,new(1,"Concurrent"),At,default);}
        async Task<WriteStatus> Own(){await using var db=fixture.Context();return await new OwnershipRepository(db).AddAsAdministratorAsync(new(community,Guid.NewGuid(),property,person,new(2026,1,1),admin,At),admin,default);}
        var archive=Archive();var own=Own();await Task.WhenAll(archive,own);
        Assert.False(archive.Result==ArchiveStatus.Updated&&own.Result==WriteStatus.Updated);
        await using var verify=fixture.Context();var home=await verify.Properties.SingleAsync();Assert.False(home.IsArchived&&await verify.Ownerships.AnyAsync());
    }
    [PostgresFact]
    public async Task PeopleSearchIsPagedAccentInsensitiveLiteralAndScoped()
    {
        await using var fixture=await ContractDatabase.CreateAsync();await using var db=fixture.Context();var community=Guid.NewGuid();var other=Guid.NewGuid();var admin=Guid.NewGuid();
        db.Users.Add(new ApplicationUser{Id=admin});db.Communities.AddRange(new Community(community,"A","UTC"),new Community(other,"B","UTC"));db.CommunityMemberships.Add(MembershipFixtures.Create(db,community,admin,true));
        for(var i=0;i<65;i++)db.People.Add(new Person(community,Guid.NewGuid(),"Veí "+i.ToString("D2"),null));
        var jose=new Person(community,Guid.NewGuid(),"José Àlex",null);db.People.AddRange(jose,new Person(other,Guid.NewGuid(),"José foreign",null),new Person(community,Guid.NewGuid(),"100% veí_1",null));await db.SaveChangesAsync();var repository=new PersonRepository(db);
        Assert.Equal(jose.Id,Assert.Single(await repository.ListAsAdministratorAsync(community,admin,new(1,10,"JOSE ALEX"),default)).Id);
        Assert.Single(await repository.ListAsAdministratorAsync(community,admin,new(1,10,"%"),default));Assert.Single(await repository.ListAsAdministratorAsync(community,admin,new(1,10,"_"),default));
        var first=await repository.ListAsAdministratorAsync(community,admin,new(1,10,"vei"),default);var second=await repository.ListAsAdministratorAsync(community,admin,new(2,10,"vei"),default);Assert.Equal(10,first.Count);Assert.Equal(10,second.Count);Assert.Empty(first.Select(x=>x.Id).Intersect(second.Select(x=>x.Id)));
        Assert.Equal(ArchiveStatus.Updated,await repository.SetArchivedAsAdministratorAsync(community,jose.Id,admin,true,new(1,"No longer active"),At,default));
        Assert.Empty(await repository.ListAsAdministratorAsync(community,admin,new(1,10,"jose"),default));Assert.Single(await repository.ListAsAdministratorAsync(community,admin,new(1,10,"jose"),default,true));
    }
}
