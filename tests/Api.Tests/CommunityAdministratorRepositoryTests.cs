using ComunitApp.Application.Common;
using ComunitApp.Application.Identity;
using ComunitApp.Domain.Communities;
using ComunitApp.Infrastructure.Identity;
using ComunitApp.Infrastructure.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Xunit;
namespace ComunitApp.Api.Tests;
public sealed class CommunityAdministratorRepositoryTests
{
    [PostgresFact]
    public async Task OnlyGlobalActorsChangeRolesWithVersionsAuditAndLastAdministratorProtection()
    {
        await using var fixture = await ContractDatabase.CreateAsync();
        var community = Guid.NewGuid(); var other = Guid.NewGuid(); var global = Guid.NewGuid(); var local = Guid.NewGuid(); var member = Guid.NewGuid(); Guid localPerson, memberPerson, foreignPerson;
        await using (var seed = fixture.Context())
        {
            seed.Users.AddRange(new ApplicationUser { Id = global },new ApplicationUser { Id = local },new ApplicationUser { Id = member });
            var role = new IdentityRole<Guid>("GlobalAdministrator") { Id = Guid.NewGuid(), NormalizedName = "GLOBALADMINISTRATOR" };
            seed.Roles.Add(role); seed.UserRoles.Add(new() { UserId = global, RoleId = role.Id });
            seed.Communities.AddRange(new Community(community,"A","UTC"),new Community(other,"B","UTC"));
            var a=MembershipFixtures.Create(seed,community,local,true); var b=MembershipFixtures.Create(seed,community,member); var c=MembershipFixtures.Create(seed,other,member);
            localPerson=a.PersonId; memberPerson=b.PersonId; foreignPerson=c.PersonId;seed.CommunityMemberships.AddRange(a,b,c); await seed.SaveChangesAsync();
        }
        await using var db=fixture.Context(); var repository=new CommunityAdministratorRepository(db); var at=DateTimeOffset.UtcNow;
        Assert.Empty(await repository.ListAsync(community,local,new(),default));
        Assert.Equal(WriteStatus.NotFound,await repository.ChangeAsync(community,memberPerson,local,new(1,true,"Denied local promotion"),at,default));
        Assert.Equal(WriteStatus.NotFound,await repository.ChangeAsync(community,foreignPerson,global,new(1,true,"Wrong tenant"),at,default));
        Assert.Equal(WriteStatus.Conflict,await repository.ChangeAsync(community,localPerson,global,new(1,false,"Last admin"),at,default));
        Assert.Equal(WriteStatus.Updated,await repository.ChangeAsync(community,memberPerson,global,new(1,true,"Global appointment"),at,default));
        Assert.Equal(WriteStatus.Conflict,await repository.ChangeAsync(community,memberPerson,global,new(1,false,"Stale"),at,default));
        Assert.Equal(WriteStatus.Conflict,await new CommunityUserRepository(db).ChangeAsync(community,memberPerson,local,new(2,false,null,"Cannot bypass roles by disabling"),at,default));
        Assert.Equal(WriteStatus.Updated,await repository.ChangeAsync(community,localPerson,global,new(1,false,"Global removal"),at,default));
        Assert.Single(await db.CommunityMemberships.Where(x=>x.CommunityId==community&&x.IsAdministrator).ToListAsync());
        Assert.Equal(2,await db.CommunityAccessAudits.CountAsync());Assert.All(await db.CommunityAccessAudits.ToListAsync(),x=>Assert.Equal(global,x.ActorUserId));
        Assert.False((await db.CommunityMemberships.SingleAsync(x=>x.CommunityId==other)).IsAdministrator);
        Assert.False(await db.CommunityMemberships.IgnoreQueryFilters().AnyAsync(x=>x.UserId==global));
        await db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM \"AspNetUserRoles\" WHERE \"UserId\"={global}");
        Assert.Equal(WriteStatus.NotFound,await repository.ChangeAsync(community,localPerson,global,new(2,true,"Revoked global role"),at,default));
    }
    [PostgresFact]
    public async Task ConcurrentGlobalRemovalsKeepOneAdministratorAndAuditFailureRollsBackRole()
    {
        await using var fixture = await ContractDatabase.CreateAsync();
        var community = Guid.NewGuid(); var global = Guid.NewGuid(); var first = Guid.NewGuid(); var second = Guid.NewGuid(); Guid p1, p2;
        await using (var seed = fixture.Context())
        {
            seed.Users.AddRange(new ApplicationUser { Id = global }, new ApplicationUser { Id = first }, new ApplicationUser { Id = second });
            var role = new IdentityRole<Guid>("GlobalAdministrator") { Id = Guid.NewGuid(), NormalizedName = "GLOBALADMINISTRATOR" };
            seed.Roles.Add(role); seed.UserRoles.Add(new() { UserId = global, RoleId = role.Id }); seed.Communities.Add(new Community(community,"A","UTC"));
            var a=MembershipFixtures.Create(seed,community,first,true); var b=MembershipFixtures.Create(seed,community,second,true);p1=a.PersonId;p2=b.PersonId;
            seed.CommunityMemberships.AddRange(a,b); await seed.SaveChangesAsync();
        }
        await using (var fail = fixture.Context())
        {
            await fail.Database.ExecuteSqlRawAsync("CREATE FUNCTION reject_role_audit() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RAISE EXCEPTION 'test audit failure'; END; $$; CREATE TRIGGER reject_role_audit BEFORE INSERT ON \"CommunityAccessAudits\" FOR EACH ROW EXECUTE FUNCTION reject_role_audit();");
            await Assert.ThrowsAsync<DbUpdateException>(()=>new CommunityAdministratorRepository(fail).ChangeAsync(community,p1,global,new(1,false,"Must roll back"),DateTimeOffset.UtcNow,default));
            await fail.Database.ExecuteSqlRawAsync("DROP TRIGGER reject_role_audit ON \"CommunityAccessAudits\"; DROP FUNCTION reject_role_audit();");
        }
        async Task<WriteStatus> Remove(Guid person) { await using var db=fixture.Context();return await new CommunityAdministratorRepository(db).ChangeAsync(community,person,global,new(1,false,"Concurrent removal"),DateTimeOffset.UtcNow,default); }
        var results=await Task.WhenAll(Remove(p1),Remove(p2));Assert.Single(results,x=>x==WriteStatus.Updated);Assert.Single(results,x=>x==WriteStatus.Conflict);
        await using var verify=fixture.Context();Assert.Single(await verify.CommunityMemberships.Where(x=>x.IsAdministrator).ToListAsync());Assert.Single(await verify.CommunityAccessAudits.ToListAsync());
    }
}
