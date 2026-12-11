using ComunitApp.Domain.Allocation;
using ComunitApp.Domain.Communities;
using ComunitApp.Domain.Expenses;

namespace ComunitApp.Domain.Assessments;

public sealed record InstallmentAllocation(int Number, DateOnly DueDate, IReadOnlyList<AllocationShare> Shares);

public static class PropertyInstallments
{
    // Allocate each installment against the approved balances still outstanding.
    // Split uses exact cents and breaks equal remainders by ordinal property name and ID.
    public static IEnumerable<InstallmentAllocation> Generate(IReadOnlyList<AllocationShareInput> balances,
        IReadOnlyList<ScheduledAmount> schedule)
    {
        if (balances.Any(b => b.Weight < 0 || decimal.Round(b.Weight, 2) != b.Weight || b.Weight > AllocationCalculator.MaximumAmount))
            throw new DomainRuleException("assessment.balance.invalid");
        var installments = AssessmentSchedule.Validate(balances.Sum(b => b.Weight), schedule);
        var remaining = balances.ToArray();
        for (var index = 0; index < installments.Count; index++)
        {
            var installment = installments[index];
            EuroMoney.TryParse(installment.Amount, out var amount);
            var shares = AllocationCalculator.Split(amount, remaining);
            for (var i = 0; i < remaining.Length; i++)
                remaining[i] = remaining[i] with { Weight = remaining[i].Weight - shares[i].Amount };
            yield return new(index + 1, installment.DueDate, shares);
        }
    }
}
