using ComunitApp.Application.Common;
using ComunitApp.Application.Coefficients;
using ComunitApp.Application.Identity;
using ComunitApp.Domain.Coefficients;
using ComunitApp.Domain.Communities;
using NSubstitute;
using Xunit;

namespace ComunitApp.Application.Tests;
public sealed class PropertyCoefficientTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 6, 21, 0, 0, TimeSpan.Zero);
    [Theory]
    [InlineData("0", true)] [InlineData("12.123456", true)] [InlineData("100", true)]
    [InlineData("0.0000001", false)] [InlineData("12.1234560", false)] [InlineData("-1", false)]
    [InlineData("1e2", false)] [InlineData("1,25", false)] [InlineData("NaN", false)] [InlineData("", false)]
    [InlineData("9999999999999999999999.999999", true)] [InlineData("10000000000000000000000", false)]
    public void DecimalTextIsExactAndNeverRounded(string value, bool valid) => Assert.Equal(valid, PropertyCoefficientRevision.TryParse(value, out _));
    [Fact]
    public void DomainDistinguishesModelsAndRejectsRounding()
    {
        PropertyCoefficientRevision Revision(decimal value, CoefficientModel model) => new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 1, value, model, "Setup", Guid.NewGuid(), Now);
        Assert.Equal(0m, Revision(0, CoefficientModel.Percentage).Value);
        Assert.Throws<DomainRuleException>(() => Revision(100.000001m, CoefficientModel.Percentage));
        Assert.Equal(100.000001m, Revision(100.000001m, CoefficientModel.RelativeWeight).Value);
        Assert.Throws<DomainRuleException>(() => Revision(0.0000001m, CoefficientModel.RelativeWeight));
    }
    [Fact]
    public async Task WritesCarryPolicyVersionActorReasonAndControlledTime()
    {
        var repository = Substitute.For<IPropertyCoefficientRepository>(); var policies = Substitute.For<ICoefficientPolicyRepository>();
        var current = Substitute.For<ICurrentAccount>(); var user = Guid.NewGuid(); var community = Guid.NewGuid(); var property = Guid.NewGuid(); var policy = Guid.NewGuid(); current.UserId.Returns(user);
        policies.GetAsAdministratorAsync(community,user,default).Returns(new CoefficientPolicyState("Percentage",1,Now,"Setup",policy));
        repository.GetAsAdministratorAsync(community,property,user,default).Returns(new PropertyCoefficientSnapshot(0,null,null,null));
        repository.AppendAsAdministratorAsync(Arg.Any<PropertyCoefficientRevision>(),0,user,default).Returns(WriteStatus.Updated);
        var service = new PropertyCoefficientService(repository,policies,current,new FixedTime());
        Assert.Null((await service.ChangeAsync(community,property,new("12.123456"," Setup ",0,1),default)).Error);
        await repository.Received().AppendAsAdministratorAsync(Arg.Is<PropertyCoefficientRevision>(r=>r.Value==12.123456m && r.PolicyRevisionId==policy && r.ChangedByUserId==user && r.EffectiveFrom==Now && r.Reason=="Setup"),0,user,default);
        Assert.Equal(Failure.Conflict,(await service.ChangeAsync(community,property,new("12","Stale",0,2),default)).Error);
        Assert.Equal(Failure.Invalid,(await service.ChangeAsync(community,property,new("101","Range",0,1),default)).Error);
        Assert.Equal(Failure.Invalid,(await service.ChangeAsync(community,property,new("1.1234567","Precision",0,1),default)).Error);
    }
    [Fact]
    public async Task ModelChangesKeepOldValuesInHistoryButCurrentValueBecomesPending()
    {
        var repository = Substitute.For<IPropertyCoefficientRepository>();var policies = Substitute.For<ICoefficientPolicyRepository>();var current = Substitute.For<ICurrentAccount>();
        var user=Guid.NewGuid();var community=Guid.NewGuid();var property=Guid.NewGuid();var oldPolicy=Guid.NewGuid();current.UserId.Returns(user);
        repository.GetAsAdministratorAsync(community,property,user,default).Returns(new PropertyCoefficientSnapshot(1,oldPolicy,0,Now));
        policies.GetAsAdministratorAsync(community,user,default).Returns(new CoefficientPolicyState("Percentage",1,Now,"Setup",oldPolicy));
        var service=new PropertyCoefficientService(repository,policies,current,new FixedTime());
        Assert.Equal("0",(await service.GetAsync(community,property,default)).Value!.Value);
        Assert.Equal(Failure.Invalid,(await service.ChangeAsync(community,property,new("0","No-op",1,1),default)).Error);
        policies.GetAsAdministratorAsync(community,user,default).Returns(new CoefficientPolicyState("RelativeWeight",2,Now,"Change",Guid.NewGuid()));
        Assert.Null((await service.GetAsync(community,property,default)).Value!.Value);
        Assert.Equal(1,(await service.GetAsync(community,property,default)).Value!.Version);
        await repository.DidNotReceive().AppendAsAdministratorAsync(Arg.Any<PropertyCoefficientRevision>(),Arg.Any<long>(),user,default);
    }
    private sealed class FixedTime : TimeProvider { public override DateTimeOffset GetUtcNow()=>Now; }
}
