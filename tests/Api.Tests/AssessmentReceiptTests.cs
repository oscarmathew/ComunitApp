using ComunitApp.Domain.Banking;
using ComunitApp.Infrastructure.Finance;
using ComunitApp.Application.Assessments;
using ComunitApp.Application.Common;
using ComunitApp.Domain.Communities;
using ComunitApp.Domain.Ownerships;
using ComunitApp.Domain.People;
using ComunitApp.Infrastructure.Identity;
using ComunitApp.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace ComunitApp.Api.Tests;

public sealed class AssessmentReceiptTests
{
    [PostgresFact]
    public async Task SingleReceiptPreservesPayerAndRequiresVersionedCorrection()
    {
        await using var fixture = await ContractDatabase.CreateAsync();
        await using var db = fixture.Context();
        var community = Guid.NewGuid(); var property = Guid.NewGuid();
        var admin = Guid.NewGuid(); var member = Guid.NewGuid();
        var seller = Guid.NewGuid(); var buyer = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        db.Users.AddRange(new ApplicationUser {Id=admin},new ApplicationUser {Id=member});
        db.Communities.Add(new Community(community,"A","UTC"));
        db.Properties.Add(new Property(community,property,"1-1",PropertyKind.Residential));
        db.CommunityMemberships.AddRange(MembershipFixtures.Create(db,community,admin,true),MembershipFixtures.Create(db,community,member));
        db.People.AddRange(new Person(community,seller,"Sortint",null),new Person(community,buyer,"Entrant",null));
        var old = new Ownership(community,Guid.NewGuid(),property,seller,new(2020,1,1),admin,now);
        old.End(new(2028,3,14),admin,now);
        var next = new Ownership(community,Guid.NewGuid(),property,buyer,new(2028,3,15),admin,now);
        db.Ownerships.AddRange(old,next);
        await db.SaveChangesAsync();

        var repository = new ReceiptRepository(db);
        var input = new ReceiptInput("Acta 1 / Façana",new(2028,3,3),"100",next.Id,0,null);
        Assert.Null(await repository.OptionsAsync(community,property,member,input.DueDate,default));
        Assert.Null(await repository.OptionsAsync(Guid.NewGuid(),property,admin,input.DueDate,default));
        Assert.Equal(Failure.Conflict,(await repository.RecordAsync(community,property,admin,null,input with {OwnershipId=Guid.NewGuid()},default)).Error);
        async Task<Outcome<ReceiptRow>> Issue()
        {
            await using var connection = fixture.Context();
            return await new ReceiptRepository(connection).RecordAsync(community,property,admin,null,input,default);
        }
        var attempts = await Task.WhenAll(Issue(),Issue());
        var issued = Assert.Single(attempts,r=>r.Error is null).Value!;
        Assert.Single(attempts,r=>r.Error==Failure.Conflict);
        Assert.Equal("Entrant",issued.PayerName);
        var correction = input with { ExpectedVersion=1,OwnershipId=old.Id,Reason="Acord entre titulars" };
        Assert.Equal(Failure.Conflict,(await repository.RecordAsync(community,property,admin,issued.Id,correction with {Amount="50"},default)).Error);
        Assert.Null((await repository.RecordAsync(community,property,admin,issued.Id,correction,default)).Error);
        Assert.Equal(Failure.Conflict,(await repository.RecordAsync(community,property,admin,issued.Id,correction,default)).Error);
        var history = await repository.ListAsync(community,property,admin,default);
        Assert.Equal(["Sortint","Entrant"],history!.Select(r=>r.PayerName));
        Assert.All(history!,r=>Assert.Equal("100.00",r.Amount));
        Assert.Equal(Failure.Conflict,(await repository.RecordAsync(community,property,admin,null,input with {DueDate=new(2028,4,1),OwnershipId=old.Id},default)).Error);
        Assert.Equal(Failure.NotFound,(await repository.RecordAsync(community,property,member,null,input,default)).Error);
        var bank = new BankAccount(community, Guid.NewGuid(), "Compte", admin, now);
        db.BankAccounts.Add(bank);
        await db.SaveChangesAsync();
        var credit = await CollectionFixtures.ImportAsync(db, bank, "100.00");
        var collections = new CollectionRepository(db);
        var candidate = Assert.Single((await collections.CandidatesAsync(credit, admin, new(Search: "SORTINT"), default)).Value!.Items);
        Assert.Equal("Assessment", candidate.Kind);
        Assert.Equal(2, candidate.Version);
        Assert.Equal(issued.Id, candidate.Id);
        Assert.Empty((await collections.CandidatesAsync(credit, admin, new(Search: "Entrant"), default)).Value!.Items);
        var immutable = await Assert.ThrowsAsync<PostgresException>(()=>db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM assessment_receipts WHERE id={issued.Id}"));
        Assert.Equal(PostgresErrorCodes.CheckViolation,immutable.SqlState);
    }
}
