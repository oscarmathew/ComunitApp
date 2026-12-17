using ComunitApp.Domain.Communities;

namespace ComunitApp.Domain.Banking;

public sealed class SepaCreditorProfile
{
    public const int NameLength = 70;
    public const int IbanEnvelopeLength = 53;

    private SepaCreditorProfile() { }

    public SepaCreditorProfile(Guid communityId, int version, Guid bankAccountId, string creditorName,
        string creditorIdentifier, string? presenterName, string? presenterIdentifier, byte[] protectedIban,
        string ibanEnding, Guid createdBy, DateTimeOffset createdAt)
    {
        if (communityId == Guid.Empty || version < 1 || bankAccountId == Guid.Empty || createdBy == Guid.Empty ||
            createdAt == default || createdAt.Offset != TimeSpan.Zero ||
            SpanishSepaData.NormalizeText(creditorName, NameLength) is null || creditorName.Trim().Length > NameLength ||
            !SpanishSepaData.IsPartyIdentifier(creditorIdentifier) ||
            (presenterName is null) != (presenterIdentifier is null) ||
            (presenterName is not null && (SpanishSepaData.NormalizeText(presenterName, NameLength) is null ||
                presenterName.Trim().Length > NameLength)) ||
            (presenterIdentifier is not null && !SpanishSepaData.IsPartyIdentifier(presenterIdentifier)) ||
            protectedIban is not { Length: IbanEnvelopeLength } ||
            ibanEnding is not { Length: 4 } || !ibanEnding.All(char.IsAsciiDigit))
            throw new DomainRuleException("sepa.settings.invalid");

        CommunityId = communityId;
        Version = version;
        BankAccountId = bankAccountId;
        CreditorName = creditorName.Trim();
        CreditorIdentifier = creditorIdentifier;
        PresenterName = presenterName?.Trim();
        PresenterIdentifier = presenterIdentifier;
        ProtectedIban = protectedIban;
        IbanEnding = ibanEnding;
        CreatedBy = createdBy;
        CreatedAt = createdAt;
    }

    public Guid CommunityId { get; private set; }
    public int Version { get; private set; }
    public Guid BankAccountId { get; private set; }
    public string CreditorName { get; private set; } = null!;
    public string CreditorIdentifier { get; private set; } = null!;
    public string? PresenterName { get; private set; }
    public string? PresenterIdentifier { get; private set; }
    public byte[] ProtectedIban { get; private set; } = null!;
    public string IbanEnding { get; private set; } = null!;
    public Guid CreatedBy { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
}
