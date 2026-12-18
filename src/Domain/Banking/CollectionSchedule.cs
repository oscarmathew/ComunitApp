namespace ComunitApp.Domain.Banking;

public static class CollectionCalendars
{
    /// <summary>Monday to Friday.</summary>
    public const string Weekdays = "Weekdays";
    /// <summary>TARGET2 settlement days: weekdays except 1 January, Good Friday, Easter Monday, 1 May, 25 and 26 December.</summary>
    public const string Target = "Target";

    public static bool IsKnown(string? calendar) => calendar is Weekdays or Target;

    public static bool IsBusinessDay(string calendar, DateOnly day)
    {
        if (day.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday) return false;
        if (calendar != Target) return true;
        if ((day.Month, day.Day) is (1, 1) or (5, 1) or (12, 25) or (12, 26)) return false;
        var easter = EasterSunday(day.Year);
        return day != easter.AddDays(-2) && day != easter.AddDays(1);
    }

    // Anonymous Gregorian algorithm.
    private static DateOnly EasterSunday(int year)
    {
        int a = year % 19, b = year / 100, c = year % 100, d = b / 4, e = b % 4, f = (b + 8) / 25, g = (b - f + 1) / 3,
            h = (19 * a + b - d - g + 15) % 30, i = c / 4, k = c % 4, l = (32 + 2 * e + 2 * i - h - k) % 7,
            m = (a + 11 * h + 22 * l) / 451, month = (h + l - 7 * m + 114) / 31, day = (h + l - 7 * m + 114) % 31 + 1;
        return new DateOnly(year, month, day);
    }
}

/// <summary>
/// Bank presentation terms of one collection account. Values are configured per bank and stay a simulation
/// until the bank confirms them; ComunitApp does not hard-code any bank's deadline.
/// </summary>
public sealed record CollectionSchedule(
    int LeadBusinessDays, int SafetyBusinessDays, TimeOnly Cutoff, string TimeZoneId, string Calendar)
{
    public const int MaxLeadBusinessDays = 15;
    public const int MaxSafetyBusinessDays = 10;

    private int Days => LeadBusinessDays + SafetyBusinessDays;

    public bool IsBusinessDay(DateOnly day) => CollectionCalendars.IsBusinessDay(Calendar, day);

    /// <summary>The latest instant to present a file for <paramref name="collectionDate"/>.</summary>
    public DateTimeOffset Deadline(DateOnly collectionDate)
    {
        var day = collectionDate;
        for (var left = Days; left > 0;)
        {
            day = day.AddDays(-1);
            if (IsBusinessDay(day)) left--;
        }
        while (!IsBusinessDay(day)) day = day.AddDays(-1);
        return Instant(day);
    }

    /// <summary>The first business collection date whose deadline is still ahead of <paramref name="now"/>.</summary>
    public DateOnly EarliestCollectionDate(DateTimeOffset now)
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById(TimeZoneId);
        var day = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, zone).DateTime);
        if (!IsBusinessDay(day) || now >= Instant(day))
            do day = day.AddDays(1); while (!IsBusinessDay(day));
        for (var left = Days; left > 0;)
        {
            day = day.AddDays(1);
            if (IsBusinessDay(day)) left--;
        }
        while (!IsBusinessDay(day)) day = day.AddDays(1);
        return day;
    }

    // A cutoff skipped by a clock change moves forward; a repeated one takes its first occurrence.
    private DateTimeOffset Instant(DateOnly day)
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById(TimeZoneId);
        var local = day.ToDateTime(Cutoff);
        while (zone.IsInvalidTime(local)) local = local.AddMinutes(30);
        var offset = zone.IsAmbiguousTime(local) ? zone.GetAmbiguousTimeOffsets(local).Max() : zone.GetUtcOffset(local);
        return new DateTimeOffset(local, offset);
    }
}
