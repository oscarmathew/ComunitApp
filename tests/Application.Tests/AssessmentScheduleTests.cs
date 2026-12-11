using ComunitApp.Domain.Assessments;
using ComunitApp.Domain.Communities;
using Xunit;

namespace ComunitApp.Application.Tests;

public sealed class AssessmentScheduleTests
{
    private static readonly DateOnly First = new(2028, 2, 29);

    [Fact]
    public void DifferentInstallmentsReconcileToTheCentAndKeepTheirCivilDates()
    {
        var schedule = AssessmentSchedule.Validate(100m,
            [new(First.AddMonths(1), "66.67"), new(First, "33.33")]);
        Assert.Equal(new ScheduledAmount(First, "33.33"), schedule[0]);
        Assert.Equal(new ScheduledAmount(First.AddMonths(1), "66.67"), schedule[1]);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-0.01")]
    [InlineData("2.001")]
    [InlineData("1e2")]
    [InlineData("1000000000000")]
    public void RejectsInvalidInstallments(string text) => Assert.Equal("assessment.installment.invalid",
        Assert.Throws<DomainRuleException>(() => AssessmentSchedule.Validate(2m, [new(First, text)])).Message);

    [Theory]
    [InlineData("1.99")]
    [InlineData("2.01")]
    public void RejectsEvenOneCentDifference(string text) => Assert.Equal("assessment.schedule.total",
        Assert.Throws<DomainRuleException>(() => AssessmentSchedule.Validate(2m, [new(First, text)])).Message);

    [Fact]
    public void RequiresAnInstallmentAndADate()
    {
        Assert.Throws<DomainRuleException>(() => AssessmentSchedule.Validate(1m, []));
        Assert.Throws<DomainRuleException>(() => AssessmentSchedule.Validate(1m, [new(default, "1")]));
        Assert.Equal("1.00", Assert.Single(AssessmentSchedule.Validate(1m, [new(First, "1")])).Amount);
    }
}
