using ComunitApp.Application.Common;
using ComunitApp.Application.Communities;
using ComunitApp.Application.Expenses;
using ComunitApp.Application.Identity;
using ComunitApp.Domain.Communities;
using ComunitApp.Domain.Expenses;
using NSubstitute;
using Xunit;
namespace ComunitApp.Application.Tests;
public sealed class ExpenseCategoryTests
{
    private static readonly DateTimeOffset Now=new(2026,12,7,18,0,0,TimeSpan.Zero);
    [Fact]
    public void CategoriesValidateAndNormalizeWithoutFinancialDefaults()
    {
        var category=new ExpenseCategory(Guid.NewGuid(),Guid.NewGuid()," Aigua ","  ");Assert.Equal("Aigua",category.Name);Assert.Equal("AIGUA",category.NormalizedName);Assert.Null(category.Description);
        Assert.Throws<DomainRuleException>(()=>category.ChangeDetails(" ",null));Assert.Throws<DomainRuleException>(()=>category.ChangeDetails("Aigua",new string('x',1001)));
        Assert.Throws<DomainRuleException>(()=>new ExpenseCategoryRevision(category.CommunityId,category.Id,Guid.NewGuid(),1,"Aigua",null," ",Guid.NewGuid(),Now));
        Assert.False(new ExpenseCategoryInputValidator().Validate(new ExpenseCategoryInput("Aigua",null,"Setup",long.MaxValue)).IsValid);
    }
    [Fact]
    public async Task CreationUsesAuthenticatedAuditAndControlledTime()
    {
        var repository=Substitute.For<IExpenseCategoryRepository>();var access=Substitute.For<ICommunityAccessPolicy>();var current=Substitute.For<ICurrentAccount>();var community=Guid.NewGuid();var user=Guid.NewGuid();current.UserId.Returns(user);access.CanAdministerAsync(community,default).Returns(true);
        repository.CreateAsAdministratorAsync(Arg.Any<ExpenseCategory>(),Arg.Any<ExpenseCategoryRevision>(),user,default).Returns(ExpenseCategoryWriteStatus.Updated);
        var service=new ExpenseCategoryService(repository,access,current,new FixedTime());var result=await service.CreateAsync(community,new(" Aigua "," Subministrament "," Alta inicial "),default);Assert.Null(result.Error);Assert.Equal("Aigua",result.Value!.Name);
        await repository.Received().CreateAsAdministratorAsync(Arg.Is<ExpenseCategory>(c=>c.CommunityId==community&&c.Name=="Aigua"&&c.Description=="Subministrament"),Arg.Is<ExpenseCategoryRevision>(r=>r.ChangedByUserId==user&&r.ChangedAt==Now&&r.Reason=="Alta inicial"&&r.Version==1),user,default);
    }
    [Fact]
    public async Task ScopeAndVersionsBlockInvalidWritesAndDuplicatesHaveAFieldError()
    {
        var repository=Substitute.For<IExpenseCategoryRepository>();var access=Substitute.For<ICommunityAccessPolicy>();var current=Substitute.For<ICurrentAccount>();var community=Guid.NewGuid();var category=Guid.NewGuid();var user=Guid.NewGuid();current.UserId.Returns(user);var service=new ExpenseCategoryService(repository,access,current,new FixedTime());
        Assert.Equal(Failure.NotFound,(await service.CreateAsync(community,new("Aigua",null,"Setup"),default)).Error);
        await repository.DidNotReceive().CreateAsAdministratorAsync(Arg.Any<ExpenseCategory>(),Arg.Any<ExpenseCategoryRevision>(),user,default);
        repository.GetAsAdministratorAsync(community,category,user,default).Returns(new ExpenseCategoryDetails(category,"Aigua",null,2));
        Assert.Equal(Failure.Conflict,(await service.UpdateAsync(community,category,new("Gas",null,"Stale",1),default)).Error);
        Assert.Equal(Failure.Invalid,(await service.UpdateAsync(community,category,new("Aigua",null,"No change",2),default)).Error);
        await repository.DidNotReceive().UpdateAsAdministratorAsync(Arg.Any<ExpenseCategoryRevision>(),Arg.Any<long>(),user,default);
        repository.UpdateAsAdministratorAsync(Arg.Any<ExpenseCategoryRevision>(),2,user,default).Returns(ExpenseCategoryWriteStatus.DuplicateName);
        var duplicate=await service.UpdateAsync(community,category,new("Gas",null,"Rename",2),default);Assert.Equal(Failure.Invalid,duplicate.Error);Assert.Contains("expenseCategory.name.duplicate",duplicate.ValidationErrors!["name"]);
    }
    private sealed class FixedTime : TimeProvider { public override DateTimeOffset GetUtcNow() => Now; }
}
