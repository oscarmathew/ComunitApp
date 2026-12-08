using ComunitApp.Application.Common;
using ComunitApp.Domain.Communities;
using ComunitApp.Domain.Governance;
using ComunitApp.Domain.People;
using ComunitApp.Infrastructure.Identity;
using ComunitApp.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using Xunit;
namespace ComunitApp.Api.Tests;
public sealed class BoardRepositoryTests
{
    private static readonly DateTimeOffset At=new(2026,12,8,12,0,0,TimeSpan.Zero);
    private static BoardRevision Revision(Guid community, Guid actor, long version, Guid? president, bool confirmed=true, Guid? other=null)
    {
        var id=Guid.NewGuid();List<BoardSeat> seats=[new(community,id,BoardSeat.PresidentRoleId,"President",president)];
        if(other.HasValue)seats.Add(new(community,id,Guid.NewGuid(),"Secretari",other));
        return new(community,id,version,confirmed,new(2026,12,8),actor,At,"Test board version "+version,seats);
    }
    [PostgresFact]
    public async Task DraftsPreserveCurrentBoardRenewalsPreserveHistoryAndOfficersNeedNoAccount()
    {
        await using var fixture=await ContractDatabase.CreateAsync();await using var db=fixture.Context();
        var community=Guid.NewGuid();var other=Guid.NewGuid();var admin=Guid.NewGuid();var member=Guid.NewGuid();var offline=Guid.NewGuid();var successor=Guid.NewGuid();var foreign=Guid.NewGuid();
        db.Users.AddRange(new ApplicationUser{Id=admin},new ApplicationUser{Id=member});db.Communities.AddRange(new Community(community,"A","Europe/Madrid"),new Community(other,"B","UTC"));
        db.CommunityMemberships.AddRange(MembershipFixtures.Create(db,community,admin,true),MembershipFixtures.Create(db,community,member));
        db.People.AddRange(new Person(community,offline,"Offline president",null),new Person(community,successor,"Next president",null),new Person(other,foreign,"Foreign person",null));await db.SaveChangesAsync();var repository=new BoardRepository(db);
        Assert.Null(await repository.GetAsync(community,member,At,default));Assert.Null(await repository.GetAsync(other,admin,At,default));
        var empty=await repository.GetAsync(community,admin,At,default);Assert.Equal(0,empty!.Version);Assert.Null(empty.Current);
        Assert.Equal(WriteStatus.Updated,await repository.AppendAsync(Revision(community,admin,1,null,false),0,default));
        var draft=await repository.GetAsync(community,admin,At,default);Assert.NotNull(draft!.Draft);Assert.Null(draft.Current);
        var first=Revision(community,admin,2,offline,true,offline);Assert.Equal(WriteStatus.Updated,await repository.AppendAsync(first,1,default));
        Assert.Equal(WriteStatus.NotFound,await repository.AppendAsync(Revision(community,admin,3,foreign),2,default));
        Assert.Equal(WriteStatus.Updated,await repository.AppendAsync(Revision(community,admin,3,successor,false),2,default));
        var pending=await repository.GetAsync(community,admin,At,default);Assert.Equal(offline,pending!.Current!.Seats.Single(x=>x.IsPresident).PersonId);Assert.Equal(successor,pending.Draft!.Seats.Single().PersonId);
        Assert.Equal(WriteStatus.Updated,await repository.AppendAsync(Revision(community,admin,4,successor),3,default));
        var current=await repository.GetAsync(community,admin,At,default);Assert.Null(current!.Draft);Assert.Equal(successor,current.Current!.Seats.Single().PersonId);
        Assert.Equal(offline,(await repository.RevisionAsync(community,first.Id,admin,default))!.Seats.Single(x=>x.IsPresident).PersonId);
        Assert.Null(await repository.RevisionAsync(other,first.Id,admin,default));Assert.Equal(4,(await repository.HistoryAsync(community,admin,new(),default)).Count);
        Assert.False(await db.CommunityMemberships.IgnoreQueryFilters().AnyAsync(m=>m.PersonId==offline||m.PersonId==successor));Assert.Equal(2,await db.Users.CountAsync());
        await Assert.ThrowsAsync<PostgresException>(()=>db.Database.ExecuteSqlInterpolatedAsync($"UPDATE \"BoardSeats\" SET \"PersonId\"={successor} WHERE \"CommunityId\"={community} AND \"RevisionId\"={first.Id}"));
        await Assert.ThrowsAsync<PostgresException>(()=>db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM \"BoardRevisions\" WHERE \"CommunityId\"={community}"));
        await Assert.ThrowsAsync<PostgresException>(()=>db.GetService<IMigrator>().MigrateAsync("20261208214503_RequireCommunityPersonAndAccessAudit"));
    }
    [PostgresFact]
    public async Task ConcurrentEditsConflictAndFailedSeatInsertRollsBackWholeRevision()
    {
        await using var fixture=await ContractDatabase.CreateAsync();var community=Guid.NewGuid();var admin=Guid.NewGuid();Guid person;
        await using(var seed=fixture.Context()){seed.Users.Add(new ApplicationUser{Id=admin});seed.Communities.Add(new Community(community,"A","UTC"));var m=MembershipFixtures.Create(seed,community,admin,true);person=m.PersonId;seed.CommunityMemberships.Add(m);await seed.SaveChangesAsync();}
        async Task<WriteStatus> Save(){await using var db=fixture.Context();return await new BoardRepository(db).AppendAsync(Revision(community,admin,1,person),0,default);}
        var results=await Task.WhenAll(Save(),Save());Assert.Single(results,x=>x==WriteStatus.Updated);Assert.Single(results,x=>x==WriteStatus.Conflict);
        await using(var fail=fixture.Context()){
            await fail.Database.ExecuteSqlRawAsync("CREATE FUNCTION reject_board_seat() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RAISE EXCEPTION 'test failure'; END; $$; CREATE TRIGGER reject_board_seat BEFORE INSERT ON \"BoardSeats\" FOR EACH ROW EXECUTE FUNCTION reject_board_seat();");
            await Assert.ThrowsAsync<DbUpdateException>(()=>new BoardRepository(fail).AppendAsync(Revision(community,admin,2,person),1,default));
            await fail.Database.ExecuteSqlRawAsync("DROP TRIGGER reject_board_seat ON \"BoardSeats\"; DROP FUNCTION reject_board_seat();");
        }
        await using var verify=fixture.Context();Assert.Single(await verify.BoardRevisions.ToListAsync());Assert.Single(await verify.BoardSeats.ToListAsync());
        await Assert.ThrowsAsync<PostgresException>(()=>verify.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO \"BoardRevisions\" (\"CommunityId\",\"Id\",\"Version\",\"Confirmed\",\"EffectiveOn\",\"ActorUserId\",\"At\",\"Reason\") VALUES ({community},{Guid.NewGuid()},2,true,{new DateOnly(2026,12,8)},{admin},{At},'No president')"));
    }
}
