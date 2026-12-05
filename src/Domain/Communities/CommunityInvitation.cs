using System.ComponentModel.DataAnnotations;

namespace ComunitApp.Domain.Communities;

public sealed class CommunityInvitation
{
    private CommunityInvitation() { }
    public CommunityInvitation(Guid id, Guid communityId, Guid issuedByUserId, string email,
        string tokenHash, DateTimeOffset expiresAt)
    {
        if (id == Guid.Empty || communityId == Guid.Empty || issuedByUserId == Guid.Empty)
            throw new DomainRuleException("invitation.id.invalid");
        if (!ValidEmail(email)) throw new DomainRuleException("invitation.email.invalid");
        if (string.IsNullOrEmpty(tokenHash) || tokenHash.Length != 64 || !tokenHash.All(Uri.IsHexDigit))
            throw new DomainRuleException("invitation.hash.invalid");
        if (expiresAt == default || expiresAt.Offset != TimeSpan.Zero)
            throw new DomainRuleException("invitation.expiry.invalid");
        Id = id;
        CommunityId = communityId;
        IssuedByUserId = issuedByUserId;
        Email = email.Trim();
        TokenHash = tokenHash;
        ExpiresAt = expiresAt;
    }
    public Guid Id { get; private set; }
    public Guid CommunityId { get; private set; }
    public Guid IssuedByUserId { get; private set; }
    public string Email { get; private set; } = string.Empty;
    public string TokenHash { get; private set; } = string.Empty;
    public DateTimeOffset ExpiresAt { get; private set; }
    public DateTimeOffset? AcceptedAt { get; private set; }
    public static bool ValidEmail(string? email) => !string.IsNullOrWhiteSpace(email) &&
        email.Trim().Length <= 256 && new EmailAddressAttribute().IsValid(email.Trim());
    public bool CanBeAcceptedAt(DateTimeOffset now) => AcceptedAt is null && ExpiresAt > now;
    public void Accept(DateTimeOffset now)
    {
        if (!CanBeAcceptedAt(now)) throw new DomainRuleException("invitation.unavailable");
        AcceptedAt = now.ToUniversalTime();
    }
}
