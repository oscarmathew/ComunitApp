namespace ComunitApp.Domain.Assessments;

public sealed record OwnershipPeriod(Guid Id, Guid PersonId, string Name, DateOnly From, DateOnly? To);

public static class ReceiptPayers
{
    // ValidTo is the last day owned. Include the previous day to detect a sale on the first.
    public static IReadOnlyList<OwnershipPeriod> Eligible(DateOnly due, IReadOnlyList<OwnershipPeriod> periods)
    {
        var first = new DateOnly(due.Year, due.Month, 1);
        var last = new DateOnly(due.Year, due.Month, DateTime.DaysInMonth(due.Year, due.Month));
        var active = periods.Where(p => p.From <= last && (p.To is null || p.To >= first)).ToList();
        var starts = active.Where(p => p.From >= first).ToList();
        if (starts.Count == 1)
        {
            var next = starts[0];
            var previous = periods.Where(p => p.To?.DayNumber == next.From.DayNumber - 1).ToList();
            if (previous.Count > 1) return [];
            if (previous.Count == 1 && previous[0].PersonId != next.PersonId &&
                active.All(p => p.Id == next.Id || p.Id == previous[0].Id) &&
                (next.To is null || next.To >= last))
                return [previous[0], next];
        }
        if (active.Count == 1 && active[0].From <= due && (active[0].To is null || active[0].To >= due))
            return active;
        return [];
    }
}
