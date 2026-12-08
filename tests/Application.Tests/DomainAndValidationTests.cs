using ComunitApp.Application.Common;
using ComunitApp.Application.Communities;
using ComunitApp.Application.Properties;
using ComunitApp.Domain.Communities;
using Xunit;

namespace ComunitApp.Application.Tests;

public sealed class DomainAndValidationTests
{
    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public void CommunityRejectsInvalidNamesAtConstructionAndMutation(string invalid)
    {
        var id = Guid.NewGuid();
        Assert.Throws<DomainRuleException>(() => new Community(id, invalid, "Europe/Madrid"));
        var community = new Community(id, "Valid", "Europe/Madrid");
        Assert.Throws<DomainRuleException>(() => community.Rename(invalid, "Europe/Madrid"));
        Assert.Equal("Valid", community.Name);
    }

    [Fact]
    public void CommunityRejectsInvalidTimeZoneAndRetainsPreviousState()
    {
        var community = new Community(Guid.NewGuid(), "Original", "Europe/Madrid");
        Assert.Throws<DomainRuleException>(() => community.Rename("Changed", "invalid/zone"));
        Assert.Equal("Original", community.Name);
        Assert.Equal("Europe/Madrid", community.TimeZoneId);
    }

    [Fact]
    public void PropertyRejectsUndefinedKindAndRetainsPreviousState()
    {
        var property = new Property(Guid.NewGuid(), Guid.NewGuid(), "Flat", PropertyKind.Residential);
        Assert.Throws<DomainRuleException>(() => property.ChangeDetails("Local", (PropertyKind)999));
        Assert.Equal(PropertyKind.Residential, property.Kind);
        Assert.Equal("Flat", property.Name);
    }

    [Fact]
    public void DomainIdentitiesAndInvitationDataAreValidated()
    {
        Assert.Throws<DomainRuleException>(() => new Community(Guid.Empty, "Name", "Europe/Madrid"));
        Assert.Throws<DomainRuleException>(() => new Property(Guid.Empty, Guid.NewGuid(), "Name", PropertyKind.Residential));
        Assert.Throws<DomainRuleException>(() => new CommunityMembership(Guid.NewGuid(), Guid.Empty, Guid.NewGuid()));
        Assert.Throws<DomainRuleException>(() => new CommunityInvitation(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            "invalid", new string('A', 64), DateTimeOffset.UtcNow));
    }

    [Fact]
    public void ValidatorsReturnStableCodes()
    {
        var community = new CommunityInputValidator().Validate(new CommunityInput("", "invalid"));
        Assert.Contains(community.Errors, error => error.ErrorCode == "community.name.invalid");
        Assert.Contains(community.Errors, error => error.ErrorCode == "community.timeZone.invalid");
        var property = new PropertyInputValidator().Validate(new PropertyInput("Flat", "unknown"));
        Assert.Contains(property.Errors, error => error.ErrorCode == "property.kind.invalid");
    }

    [Theory]
    [InlineData(0, 50)]
    [InlineData(1, 0)]
    [InlineData(1, 101)]
    [InlineData(int.MaxValue, 50)]
    public void PageSizeAndOffsetAreBounded(int page, int size) =>
        Assert.False(new PageQueryValidator().Validate(new PageQuery(page, size)).IsValid);
}
