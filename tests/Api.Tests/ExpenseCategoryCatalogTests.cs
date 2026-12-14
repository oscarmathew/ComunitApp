using System.Text;
using ComunitApp.Application.Common;
using ComunitApp.Application.Expenses;
using ComunitApp.Domain.Communities;
using ComunitApp.Infrastructure.Identity;
using ComunitApp.Infrastructure.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Xunit;
using static ComunitApp.Api.Tests.XlsxFixture;

namespace ComunitApp.Api.Tests;

public sealed class ExpenseCategoryCatalogTests
{
    [PostgresFact]
    public async Task TemplatesAreGlobalButCopiesAreIndependentAuditedAndAtomic()
    {
        await using var fixture = await ContractDatabase.CreateAsync();
        await using var db = fixture.Context();
        var admin = Guid.NewGuid();
        var global = Guid.NewGuid();
        var first = Guid.NewGuid();
        var other = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        db.Users.AddRange(new ApplicationUser { Id = admin }, new ApplicationUser { Id = global });
        db.Communities.AddRange(new Community(first, "First", "UTC"), new Community(other, "Other", "UTC"));
        db.CommunityMemberships.Add(MembershipFixtures.Create(db, first, admin, true));
        var role = new IdentityRole<Guid>("GlobalAdministrator") { Id = Guid.NewGuid(), NormalizedName = "GLOBALADMINISTRATOR" };
        db.Roles.Add(role);
        db.UserRoles.Add(new IdentityUserRole<Guid> { UserId = global, RoleId = role.Id });
        await db.SaveChangesAsync();
        var catalog = new CategoryCatalogRepository(db);
        Assert.Null(await catalog.ReadAsync(null, admin, default));
        Assert.Null(await catalog.ReadAsync(other, admin, default));
        var snapshot = (await catalog.ReadAsync(first, admin, default))!;
        Assert.Empty(snapshot.Existing);
        var water = snapshot.Items.Single(i => i.Name == "Aigua");
        var copy = new CategoryCopy("Aigua comunitària", water.Id, water.Version);
        var change = new CatalogChange(water.Id, water.GroupId, "Aigua potable", true, 1);
        Assert.Equal(Failure.Forbidden, (await catalog.ChangeAsync(change, admin, default)).Error);
        Assert.Equal(Failure.NotFound, (await catalog.CopyAsync(other, admin, [copy], now, default)).Error);
        var result = await catalog.CopyAsync(first, admin, [copy,copy,new(" AIGUA COMUNITÀRIA "),new("Piscina")], now, default);
        Assert.Equal(new CopyResult(2,2), result.Value);
        Assert.Equal(new CopyResult(0,1), (await catalog.CopyAsync(first, admin, [copy with {Name="Different"}], now, default)).Value);
        Assert.Equal(2, await db.ExpenseCategoryRevisions.CountAsync());
        Assert.Null((await catalog.ChangeAsync(change, global, default)).Error);
        Assert.Equal(Failure.Conflict, (await catalog.ChangeAsync(change, global, default)).Error);
        Assert.Equal(Failure.Conflict, (await catalog.CopyAsync(first, admin, [new("Rollback"),copy], now, default)).Error);
        Assert.Equal(2, await db.ExpenseCategories.CountAsync());
        Assert.Equal("Aigua comunitària", (await catalog.ReadAsync(first, admin, default))!.Existing.Single(e=>e.TemplateId==water.Id).Name);
        Assert.Equal(new CopyResult(1,0), (await catalog.CopyAsync(other, global, [copy with {Version=2}], now, default)).Value);
        Assert.Null((await catalog.ChangeAsync(change with { Version=2, Active=false }, global, default)).Error);
        Assert.DoesNotContain((await catalog.ReadAsync(first, admin, default))!.Items, i=>i.Id==water.Id);
        Assert.Equal(3,await db.ExpenseCategoryRevisions.CountAsync());
    }

    [Fact]
    public async Task FilePreviewUnderstandsQuotedCsvAndRejectsFormulasAndAmbiguousWorkbooks()
    {
        var reader = new CategoryFileReader();
        using var csv = new MemoryStream(Encoding.UTF8.GetBytes("Nom;Descripció\nNeteja;\"Escala; pati\""));
        Assert.Equal(new CategoryCopy("Neteja", Description:"Escala; pati"), Assert.Single((await reader.ReadAsync(csv,".csv",default))!));
        var header = Row(1,Cell("A1","Nom"));
        var sheet = header + Row(2,Cell("A2","Aigua"));
        using var valid = new MemoryStream(Create(sheet));
        Assert.Equal("Aigua", Assert.Single((await reader.ReadAsync(valid,".xlsx",default))!).Name);
        using var multiple = new MemoryStream(Create(sheet,sheet));
        Assert.Null(await reader.ReadAsync(multiple,".xlsx",default));
        using var formula = new MemoryStream(Create(header + Row(2,"<c r=\"A2\"><f>1+1</f><v>2</v></c>")));
        Assert.Null(await reader.ReadAsync(formula,".xlsx",default));
    }
}
