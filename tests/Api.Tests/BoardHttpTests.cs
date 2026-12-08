using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ComunitApp.Domain.Communities;
using ComunitApp.Domain.Governance;
using ComunitApp.Domain.People;
using ComunitApp.Infrastructure;
using ComunitApp.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
namespace ComunitApp.Api.Tests;
public sealed class BoardHttpTests
{
    [PostgresFact]
    public async Task OfficerWithoutAccountGetsNoTechnicalRoleAndOnlyLocalAdministratorsManageBoards()
    {
        await using var fixture=await ContractDatabase.CreateAsync();using var factory=new WebApplicationFactory<Program>().WithWebHostBuilder(b=>b.UseSetting("ConnectionStrings:Postgres",fixture.ConnectionString));
        var community=Guid.NewGuid();var admin=Guid.NewGuid();var global=Guid.NewGuid();var person=Guid.NewGuid();const string password="ComunitApp2026!";
        await using(var scope=factory.Services.CreateAsyncScope()){
            var db=scope.ServiceProvider.GetRequiredService<CommunityDbContext>();var users=scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();var roles=scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole<Guid>>>();
            Assert.True((await users.CreateAsync(new(){Id=admin,UserName="board-admin@example.test",Email="board-admin@example.test",EmailConfirmed=true},password)).Succeeded);
            Assert.True((await users.CreateAsync(new(){Id=global,UserName="board-global@example.test",Email="board-global@example.test",EmailConfirmed=true},password)).Succeeded);
            Assert.True((await roles.CreateAsync(new("GlobalAdministrator"))).Succeeded);Assert.True((await users.AddToRoleAsync((await users.FindByIdAsync(global.ToString()))!,"GlobalAdministrator")).Succeeded);
            db.Communities.Add(new Community(community,"A","UTC"));db.CommunityMemberships.Add(MembershipFixtures.Create(db,community,admin,true));db.People.Add(new Person(community,person,"Officer without internet",null));await db.SaveChangesAsync();
        }
        using var client=factory.CreateClient(new(){BaseAddress=new Uri("https://localhost")});using var globalClient=factory.CreateClient(new(){BaseAddress=new Uri("https://localhost")});
        (await Post(client,"/api/session/login",new{email="board-admin@example.test",password})).EnsureSuccessStatusCode();(await Post(globalClient,"/api/session/login",new{email="board-global@example.test",password})).EnsureSuccessStatusCode();
        var path=$"/api/communities/{community}/board";Assert.Equal(HttpStatusCode.NotFound,(await globalClient.GetAsync(path)).StatusCode);
        var seats=new[]{new{roleId=BoardSeat.PresidentRoleId,name="President",personId=(Guid?)null}};
        Assert.Equal(HttpStatusCode.BadRequest,(await client.PostAsJsonAsync(path,new{version=0,confirm=false,effectiveOn="2026-01-01",reason="Missing CSRF",seats})).StatusCode);
        (await Post(client,path,new{version=0,confirm=false,effectiveOn="2026-01-01",reason="Draft",seats})).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.BadRequest,(await Post(client,path,new{version=1,confirm=true,effectiveOn="2026-01-01",reason="No president holder",seats})).StatusCode);
        var assigned=new[]{new{roleId=BoardSeat.PresidentRoleId,name="President",personId=person}};
        (await Post(client,path,new{version=1,confirm=true,effectiveOn="2026-01-01",reason="Confirmed officer without account",seats=assigned})).EnsureSuccessStatusCode();
        var state=await client.GetFromJsonAsync<JsonElement>(path);Assert.Equal(person,state.GetProperty("current").GetProperty("seats")[0].GetProperty("personId").GetGuid());
        var id=state.GetProperty("current").GetProperty("id").GetGuid();Assert.Equal(HttpStatusCode.NotFound,(await globalClient.GetAsync(path+"/history/"+id)).StatusCode);
        await using var verify=factory.Services.CreateAsyncScope();var final=verify.ServiceProvider.GetRequiredService<CommunityDbContext>();Assert.Equal(2,final.Users.Count());Assert.Equal(1,final.CommunityMemberships.Count());Assert.Equal(admin,final.CommunityMemberships.Single().UserId);
    }
    private static async Task<HttpResponseMessage> Post(HttpClient client,string path,object body){var csrf=await client.GetFromJsonAsync<JsonElement>("/api/session/csrf");using var request=new HttpRequestMessage(HttpMethod.Post,path){Content=JsonContent.Create(body)};request.Headers.Add("X-CSRF-TOKEN",csrf.GetProperty("token").GetString());return await client.SendAsync(request);}
}
