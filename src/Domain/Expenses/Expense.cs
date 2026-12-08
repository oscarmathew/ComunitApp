using System.Globalization;
using ComunitApp.Domain.Communities;
namespace ComunitApp.Domain.Expenses;

public static class EuroMoney
{
    public const string Currency = "EUR";
    public static bool TryParse(string? text, out decimal amount, bool signed = false)
    {
        amount = 0;
        if (string.IsNullOrEmpty(text)) return false;
        var value = text.AsSpan();
        if (signed && value[0] == '-') value = value[1..];
        var parts = value.ToString().Split('.');
        if (parts.Length is < 1 or > 2 || parts[0].Length is 0 or > 26 ||
            parts.Any(part => part.Length == 0 || part.Any(c => c is < '0' or > '9')) ||
            (parts.Length == 2 && parts[1].Length > 2)) return false;
        return decimal.TryParse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
            CultureInfo.InvariantCulture, out amount) && (signed || amount > 0);
    }
    public static string Text(decimal amount) => amount.ToString("0.00", CultureInfo.InvariantCulture);
}
public sealed class Expense
{
    private Expense() { }
    public Expense(Guid communityId, Guid id, Guid categoryId, DateOnly date, string description, string amount,
        Guid createdByUserId, DateTimeOffset createdAt, string origin)
    {
        if (communityId == Guid.Empty || id == Guid.Empty || categoryId == Guid.Empty || createdByUserId == Guid.Empty)
            throw new DomainRuleException("expense.id.invalid");
        if (date == default || !ValidDescription(description) || !EuroMoney.TryParse(amount, out var value))
            throw new DomainRuleException("expense.details.invalid");
        if (createdAt == default || createdAt.Offset != TimeSpan.Zero || origin is not ("Manual" or "Statement"))
            throw new DomainRuleException("expense.audit.invalid");
        CommunityId = communityId; Id = id; CategoryId = categoryId; Date = date; Description = description.Trim();
        Amount = value; Currency = EuroMoney.Currency; CreatedByUserId = createdByUserId; CreatedAt = createdAt; Origin = origin;
    }
    public Guid CommunityId { get; private set; }
    public Guid Id { get; private set; }
    public Guid CategoryId { get; private set; }
    public DateOnly Date { get; private set; }
    public string Description { get; private set; } = "";
    public decimal Amount { get; private set; }
    public string Currency { get; private set; } = EuroMoney.Currency;
    public string Origin { get; private set; } = "";
    public Guid CreatedByUserId { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public static bool ValidDescription(string? text) => !string.IsNullOrWhiteSpace(text) && text.Trim().Length <= 1000;
}
