using ComunitApp.Domain.Allocation;
using ComunitApp.Domain.Communities;
using ComunitApp.Domain.Expenses;

namespace ComunitApp.Domain.Assessments;

public sealed record ScheduledAmount(DateOnly DueDate, string Amount);

public static class AssessmentSchedule
{
    public static IReadOnlyList<ScheduledAmount> Validate(decimal total, IReadOnlyList<ScheduledAmount>? installments)
    {
        if (!AllocationCalculator.ValidAmount(total))
            throw new DomainRuleException("allocation.amount.invalid");
        if (installments is not { Count: > 0 })
            throw new DomainRuleException("assessment.schedule.empty");

        decimal sum = 0;
        var schedule = new List<ScheduledAmount>();
        foreach (var row in installments)
        {
            if (row is null || row.DueDate == default || !EuroMoney.TryParse(row.Amount, out var amount) ||
                !AllocationCalculator.ValidAmount(amount))
                throw new DomainRuleException("assessment.installment.invalid");
            sum += amount;
            schedule.Add(new(row.DueDate, EuroMoney.Text(amount)));
        }
        if (sum != total) throw new DomainRuleException("assessment.schedule.total");
        return schedule.OrderBy(row => row.DueDate).ToList();
    }
}
