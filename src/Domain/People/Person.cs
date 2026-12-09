using System.ComponentModel.DataAnnotations;
using ComunitApp.Domain.Communities;

namespace ComunitApp.Domain.People;

public sealed class Person
{
    private Person() { }

    public Person(Guid communityId, Guid id, string name, string? email)
    {
        if (communityId == Guid.Empty || id == Guid.Empty)
            throw new DomainRuleException("person.id.invalid");
        CommunityId = communityId;
        Id = id;
        ChangeDetails(name, email);
    }

    public Guid CommunityId { get; private set; }
    public Guid Id { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public string? Email { get; private set; }
    public long Version { get; private set; } = 1;
    public bool IsArchived { get; private set; }

    public static bool ValidName(string? name) => !string.IsNullOrWhiteSpace(name) && name.Trim().Length <= 200;
    public static bool ValidEmail(string? email) => string.IsNullOrWhiteSpace(email) ||
        (email.Trim().Length <= 256 && new EmailAddressAttribute().IsValid(email.Trim()));

    public void ChangeDetails(string name, string? email)
    {
        if (!ValidName(name)) throw new DomainRuleException("person.name.invalid");
        if (!ValidEmail(email)) throw new DomainRuleException("person.email.invalid");
        Name = name.Trim();
        Email = string.IsNullOrWhiteSpace(email) ? null : email.Trim();
    }
}
