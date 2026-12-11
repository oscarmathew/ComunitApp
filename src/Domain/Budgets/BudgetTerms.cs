using System.Globalization;
using ComunitApp.Domain.Expenses;

namespace ComunitApp.Domain.Budgets;

public static class BudgetTerms
{
    public static bool ValidPeriod(DateOnly start, DateOnly end) =>
        start != default && start.Year < 9999 && end == start.AddYears(1).AddDays(-1);

    public static bool ValidAmount(string? value) =>
        value is { Length: > 0 } && value[0] != '-' && EuroMoney.TryParse(value, out _, signed: true);

    public static bool ValidReserve(string? value)
    {
        if (value is null) return true;
        var parts = value.Split('.');
        return parts.Length <= 2 && parts[0].Length is >= 1 and <= 3 &&
            (parts.Length == 1 || parts[1].Length is >= 1 and <= 6) &&
            parts.All(part => part.All(char.IsAsciiDigit)) &&
            decimal.TryParse(value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var rate) && rate <= 100;
    }
}
