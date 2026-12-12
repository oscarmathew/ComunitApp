using ComunitApp.Domain.Expenses;

namespace ComunitApp.Domain.Banking;

public static class PaymentSplit
{
    public static bool Fits(decimal available, IEnumerable<(string Amount, decimal Remaining)> lines)
    {
        var any = false;
        foreach (var (amount, remaining) in lines)
        {
            if (!EuroMoney.TryParse(amount, out var value) || value > remaining || value > available)
                return false;
            available -= value;
            any = true;
        }
        return any;
    }
}
