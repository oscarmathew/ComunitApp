namespace ComunitApp.Domain.Communities;

public sealed class Contact
{
    private Contact() { }

    public Contact(Guid communityId, Guid id, string name, string trade, string? phone, string? email, string? notes)
    {
        if (communityId == Guid.Empty || id == Guid.Empty) throw new DomainRuleException("contact.id.invalid");
        CommunityId = communityId;
        Id = id;
        ChangeDetails(name, trade, phone, email, notes);
    }

    public Guid CommunityId { get; private set; }
    public Guid Id { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public string Trade { get; private set; } = string.Empty;
    public string? Phone { get; private set; }
    public string? Email { get; private set; }
    public string? Notes { get; private set; }
    public long Version { get; private set; } = 1;
    public bool IsArchived { get; private set; }
    public bool IsPreferred { get; private set; }

    public static bool ValidName(string? value) => !string.IsNullOrWhiteSpace(value) && value.Trim().Length <= 200;
    public static bool ValidTrade(string? value) => !string.IsNullOrWhiteSpace(value) && value.Trim().Length <= 100;
    public static bool ValidPhone(string? value) => string.IsNullOrWhiteSpace(value) ||
        (value.Trim().Length <= 30 && value.Trim().All(c => char.IsDigit(c) || c is '+' or ' ' or '-' or '(' or ')' or '.'));
    public static bool ValidEmail(string? value) => string.IsNullOrWhiteSpace(value) ||
        (value.Trim().Length <= 256 && value.Trim().IndexOf('@') is > 0 && !value.Trim().EndsWith('@') && !value.Trim().Contains(' '));
    public static bool ValidNotes(string? value) => value is null || value.Trim().Length <= 2000;

    public void ChangeDetails(string name, string trade, string? phone, string? email, string? notes)
    {
        if (!ValidName(name)) throw new DomainRuleException("contact.name.invalid");
        if (!ValidTrade(trade)) throw new DomainRuleException("contact.trade.invalid");
        if (!ValidPhone(phone)) throw new DomainRuleException("contact.phone.invalid");
        if (!ValidEmail(email)) throw new DomainRuleException("contact.email.invalid");
        if (!ValidNotes(notes)) throw new DomainRuleException("contact.notes.invalid");
        Name = name.Trim();
        Trade = trade.Trim();
        Phone = Blank(phone);
        Email = Blank(email);
        Notes = Blank(notes);
    }

    private static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
