using System.Globalization;
using System.Numerics;
using ComunitApp.Domain.Communities;
using ComunitApp.Domain.Expenses;

namespace ComunitApp.Domain.Budgets;

public static class BudgetArithmetic
{
    // Inputs follow the existing EUR contract (numeric(28,2)). Their sum may exceed it.
    public static string SumEuroAmounts(IEnumerable<string> amounts)
    {
        ArgumentNullException.ThrowIfNull(amounts);
        var cents = BigInteger.Zero;
        foreach (var text in amounts)
        {
            if (!EuroMoney.TryParse(text, out var amount, signed: true))
                throw new DomainRuleException("budget.amount.invalid");

            cents += new BigInteger(amount * 100m);
        }

        var euros = BigInteger.DivRem(BigInteger.Abs(cents), 100, out var remainder);
        var sign = cents.Sign < 0 ? "-" : "";
        return string.Create(CultureInfo.InvariantCulture, $"{sign}{euros}.{remainder:00}");
    }
}
