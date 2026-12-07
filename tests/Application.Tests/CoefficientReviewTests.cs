using ComunitApp.Application.Common;
using ComunitApp.Application.Coefficients;
using ComunitApp.Application.Communities;
using ComunitApp.Application.Identity;
using ComunitApp.Domain.Coefficients;
using NSubstitute;
using Xunit;
namespace ComunitApp.Application.Tests;
public sealed class CoefficientReviewTests
{
    [Theory]
    [InlineData(CoefficientModel.Percentage,0,2,2,"0",CoefficientSetStatus.ModelRequired)]
    [InlineData(CoefficientModel.Percentage,1,0,0,"0",CoefficientSetStatus.NoProperties)]
    [InlineData(CoefficientModel.Percentage,1,3,1,"100",CoefficientSetStatus.MissingValues)]
    [InlineData(CoefficientModel.Percentage,1,2,0,"99.999999",CoefficientSetStatus.PercentageTotalInvalid)]
    [InlineData(CoefficientModel.Percentage,1,2,0,"100.000001",CoefficientSetStatus.PercentageTotalInvalid)]
    [InlineData(CoefficientModel.Percentage,1,2,0,"100.000000",CoefficientSetStatus.Valid)]
    [InlineData(CoefficientModel.RelativeWeight,1,2,0,"0.000000",CoefficientSetStatus.WeightTotalInvalid)]
    [InlineData(CoefficientModel.RelativeWeight,1,2,0,"0.000001",CoefficientSetStatus.Valid)]
    [InlineData(CoefficientModel.RelativeWeight,1,8,0,"79999999999999999999999.999992",CoefficientSetStatus.Valid)]
    public void AssessesCompletenessAndTotalsWithoutTolerance(CoefficientModel model,long version,long count,long pending,string total,CoefficientSetStatus expected)
        =>Assert.Equal(expected,CoefficientSetAssessment.Evaluate(model,version,count,pending,total).Status);
    [Fact]
    public void TotalFormattingIsExactAndInvalidSnapshotsAreRejected()
    {
        Assert.Equal("100",CoefficientSetAssessment.Evaluate(CoefficientModel.Percentage,1,2,0,"100.000000").Total);
        Assert.Equal("79999999999999999999999.999992",CoefficientSetAssessment.Evaluate(CoefficientModel.RelativeWeight,1,8,0,"79999999999999999999999.999992").Total);
        Assert.Throws<ComunitApp.Domain.Communities.DomainRuleException>(()=>CoefficientSetAssessment.Evaluate(CoefficientModel.Percentage,1,1,2,"0"));
    }
    [Fact]
    public async Task ServiceChecksAccessValidatesPagingAndReturnsAnExactWindow()
    {
        var reader=Substitute.For<ICoefficientReviewReader>();var access=Substitute.For<ICommunityAccessPolicy>();var current=Substitute.For<ICurrentAccount>();var community=Guid.NewGuid();var user=Guid.NewGuid();current.UserId.Returns(user);
        var service=new CoefficientReviewService(reader,access,current);
        Assert.Equal(Failure.NotFound,(await service.GetAsync(community,new(),false,default)).Error);
        await reader.DidNotReceive().ReadAsAdministratorAsync(Arg.Any<Guid>(),Arg.Any<Guid>(),Arg.Any<PageQuery>(),Arg.Any<bool>(),default);
        access.CanAdministerAsync(community,default).Returns(true);
        Assert.Equal(Failure.Invalid,(await service.GetAsync(community,new(1,101),false,default)).Error);
        Assert.Equal(Failure.Invalid,(await service.GetAsync(community,new(1,1,null,"unknown"),false,default)).Error);
        reader.ReadAsAdministratorAsync(community,user,Arg.Is<PageQuery>(p=>p.IncludeNext&&p.PageSize==1),true,default).Returns(new CoefficientReviewSnapshot("Percentage",1,3,2,"100.000000",[new(Guid.NewGuid(),"A","Residential",null),new(Guid.NewGuid(),"B","Commercial",null)]));
        var result=await service.GetAsync(community,new(1,1),true,default);Assert.Null(result.Error);Assert.Equal("MissingValues",result.Value!.Status);Assert.Equal("100",result.Value.Total);Assert.True(result.Value.Properties.HasNext);Assert.Single(result.Value.Properties.Items);
    }
}
