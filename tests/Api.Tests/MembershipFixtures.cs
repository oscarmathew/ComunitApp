using ComunitApp.Domain.Communities;
using ComunitApp.Domain.People;
using ComunitApp.Infrastructure;
namespace ComunitApp.Api.Tests;

internal static class MembershipFixtures
{
    public static CommunityMembership Create(CommunityDbContext db, Guid community, Guid user, bool administrator = false)
    {
        var person = new Person(community, Guid.NewGuid(), "Account fixture " + user, null);
        db.People.Add(person);
        return new CommunityMembership(community, user, person.Id, administrator);
    }
}
