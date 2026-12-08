using ComunitApp.Application.Common;
using ComunitApp.Application.Communities;
using ComunitApp.Application.Governance;
using ComunitApp.Application.Identity;
using ComunitApp.Domain.Communities;
using ComunitApp.Domain.Governance;
using NSubstitute;
using Xunit;
namespace ComunitApp.Application.Tests;
public sealed class BoardTests
{
    [Fact]
    public void PresidentRoleIsRequiredButOnlyConfirmedBoardsRequireItsHolder()
    {
        var community=Guid.NewGuid();var id=Guid.NewGuid();var actor=Guid.NewGuid();var at=DateTimeOffset.UtcNow;var date=new DateOnly(2026,12,8);
        var vacant=new BoardSeat(community,id,BoardSeat.PresidentRoleId,"President",null);
        Assert.Throws<DomainRuleException>(()=>new BoardRevision(community,id,1,true,date,actor,at,"Confirm",[vacant]));
        Assert.Throws<DomainRuleException>(()=>new BoardRevision(community,id,1,false,date,actor,at,"Draft",[]));
        Assert.Single(new BoardRevision(community,id,1,false,date,actor,at,"Draft",[vacant]).Seats);
        var person=Guid.NewGuid();var president=new BoardSeat(community,id,BoardSeat.PresidentRoleId,"Ignored rename",person);
        var secretary=new BoardSeat(community,id,Guid.NewGuid(),"Secretari",person);
        var revision=new BoardRevision(community,id,1,true,date,actor,at,"Board confirmed",[president,secretary]);
        Assert.Equal("President",president.Name);Assert.Equal(2,revision.Seats.Count);
        Assert.Throws<DomainRuleException>(()=>new BoardRevision(community,id,1,true,date,actor,at,"Duplicate",[president,new(community,id,Guid.NewGuid(),"president",person)]));
        Assert.Throws<DomainRuleException>(()=>new BoardRevision(community,id,1,true,date,actor,at,"Foreign snapshot",[president,new(Guid.NewGuid(),id,Guid.NewGuid(),"Other",person)]));
    }
    [Fact]
    public void InvalidInputCannotRemovePresidentDuplicateNamesOrConfirmWithoutHolder()
    {
        var validator=new BoardInputValidator();var date=new DateOnly(2026,12,8);var role=BoardSeat.PresidentRoleId;
        Assert.True(validator.Validate(new BoardInput(0,false,date,"Draft",[new(role,"President",null)])).IsValid);
        Assert.False(validator.Validate(new BoardInput(0,true,date,"Confirm",[new(role,"President",null)])).IsValid);
        Assert.False(validator.Validate(new BoardInput(0,false,date,"No president",[new(Guid.NewGuid(),"Secretary",null)])).IsValid);
        Assert.False(validator.Validate(new BoardInput(0,false,date,"Duplicate",[new(role,"President",null),new(Guid.NewGuid()," PRESIDENT ",null)])).IsValid);
        Assert.False(validator.Validate(new BoardInput(0,false,date,"Malformed",null!)).IsValid);
        Assert.False(validator.Validate(new BoardInput(0,false,date,"Malformed",[null!])).IsValid);
    }
    [Fact]
    public async Task ServiceDeniesNonAdministratorsAndRejectsFutureConfirmationStaleVersionsAndBackdatedRenewal()
    {
        var repository=Substitute.For<IBoardRepository>();var access=Substitute.For<ICommunityAccessPolicy>();var current=Substitute.For<ICurrentAccount>();
        var community=Guid.NewGuid();var user=Guid.NewGuid();current.UserId.Returns(user);var today=new DateOnly(2026,12,8);
        var service=new BoardService(repository,access,current,TimeProvider.System);var input=new BoardInput(0,true,today,"Confirm",[new(BoardSeat.PresidentRoleId,"President",Guid.NewGuid())]);
        Assert.Equal(Failure.NotFound,(await service.SaveAsync(community,input,default)).Error);
        access.CanAdministerAsync(community,default).Returns(true);
        repository.GetAsync(community,user,Arg.Any<DateTimeOffset>(),default).Returns(new BoardState(0,today,null,null));
        Assert.Equal(Failure.Invalid,(await service.SaveAsync(community,input with {EffectiveOn=today.AddDays(1)},default)).Error);
        Assert.Equal(Failure.Conflict,(await service.SaveAsync(community,input with {Version=3},default)).Error);
        var currentBoard=new BoardDetails(Guid.NewGuid(),1,true,today,DateTimeOffset.UtcNow,"Old",user,[]);
        repository.GetAsync(community,user,Arg.Any<DateTimeOffset>(),default).Returns(new BoardState(1,today,currentBoard,null));
        Assert.Equal(Failure.Invalid,(await service.SaveAsync(community,input with {Version=1,EffectiveOn=today.AddDays(-1)},default)).Error);
        await repository.DidNotReceive().AppendAsync(Arg.Any<BoardRevision>(),Arg.Any<long>(),default);
        repository.AppendAsync(Arg.Any<BoardRevision>(),1,default).Returns(WriteStatus.Updated);
        Assert.Null((await service.SaveAsync(community,input with {Version=1},default)).Error);
    }
}
