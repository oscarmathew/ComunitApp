using ComunitApp.Domain.Banking;
using Xunit;

namespace ComunitApp.Application.Tests;

public sealed class CollectionScheduleTests
{
    private static CollectionSchedule Schedule(int lead = 2, int safety = 1, string calendar = CollectionCalendars.Target,
        int hour = 12) => new(lead, safety, new TimeOnly(hour, 0), "Europe/Madrid", calendar);

    [Fact]
    public void TargetCalendarSkipsWeekendsEasterAndFixedHolidays()
    {
        // Easter Sunday 2027 is 28 March.
        foreach (var day in new[] { "2027-01-01", "2027-03-26", "2027-03-29", "2027-05-01", "2027-12-25", "2027-12-26", "2027-02-06" })
            Assert.False(CollectionCalendars.IsBusinessDay(CollectionCalendars.Target, DateOnly.Parse(day)), day);
        Assert.True(CollectionCalendars.IsBusinessDay(CollectionCalendars.Target, new DateOnly(2027, 3, 30)));
        Assert.True(CollectionCalendars.IsBusinessDay(CollectionCalendars.Weekdays, new DateOnly(2027, 3, 29)));
        Assert.False(CollectionCalendars.IsBusinessDay(CollectionCalendars.Weekdays, new DateOnly(2027, 3, 28)));
    }

    [Fact]
    public void DeadlineCountsLeadAndSafetyBusinessDaysBackAtTheLocalCutoff()
    {
        // Friday 5 February 2027 minus three business days is Tuesday 2 February, 12:00 in Madrid (11:00 UTC).
        Assert.Equal(new DateTimeOffset(2027, 2, 2, 11, 0, 0, TimeSpan.Zero),
            Schedule().Deadline(new DateOnly(2027, 2, 5)).ToUniversalTime());
        // Tuesday 30 March 2027 skips Easter Monday, the weekend and Good Friday: Tuesday 23 March.
        Assert.Equal(new DateOnly(2027, 3, 23), DateOnly.FromDateTime(Schedule().Deadline(new DateOnly(2027, 3, 30)).DateTime));
        Assert.Equal(new DateOnly(2027, 3, 25),
            DateOnly.FromDateTime(Schedule(calendar: CollectionCalendars.Weekdays).Deadline(new DateOnly(2027, 3, 30)).DateTime));
        // Summer time: 12:00 in Madrid is 10:00 UTC.
        Assert.Equal(new DateTimeOffset(2027, 7, 5, 10, 0, 0, TimeSpan.Zero),
            Schedule(0, 0).Deadline(new DateOnly(2027, 7, 5)).ToUniversalTime());
    }

    [Fact]
    public void EarliestDateMovesToTheNextBusinessDayAfterTheCutoff()
    {
        var schedule = Schedule();
        // Tuesday 2 February 2027 before and after 12:00 in Madrid.
        Assert.Equal(new DateOnly(2027, 2, 5), schedule.EarliestCollectionDate(new DateTimeOffset(2027, 2, 2, 10, 59, 0, TimeSpan.Zero)));
        Assert.Equal(new DateOnly(2027, 2, 8), schedule.EarliestCollectionDate(new DateTimeOffset(2027, 2, 2, 11, 0, 0, TimeSpan.Zero)));
        // Saturday counts from Monday.
        Assert.Equal(new DateOnly(2027, 2, 11), schedule.EarliestCollectionDate(new DateTimeOffset(2027, 2, 6, 9, 0, 0, TimeSpan.Zero)));
    }

    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(1, 0, 23)]
    [InlineData(2, 1, 12)]
    [InlineData(5, 3, 9)]
    public void TheEarliestDateIsAlwaysStillOnTimeAndTheDayBeforeIsLate(int lead, int safety, int hour)
    {
        var schedule = Schedule(lead, safety, hour: hour);
        for (var now = new DateTimeOffset(2026, 12, 20, 0, 0, 0, TimeSpan.Zero); now.Year < 2028; now = now.AddHours(7))
        {
            var earliest = schedule.EarliestCollectionDate(now);
            Assert.True(schedule.IsBusinessDay(earliest));
            Assert.True(now < schedule.Deadline(earliest), $"{now:O}");
            var previous = earliest.AddDays(-1);
            while (!schedule.IsBusinessDay(previous)) previous = previous.AddDays(-1);
            Assert.True(now >= schedule.Deadline(previous), $"{now:O}");
        }
    }
}
