namespace ComunitApp.Application.Collections;

public interface ISepaFileGenerator
{
    byte[] Generate(SepaDebitFile file);
}

public enum SepaDebitSequence { First, Recurring, Final, OneOff }

public sealed record SepaParty(string Name, string Identifier);
public sealed record SepaDebit(
    string EndToEndId, string MandateId, DateOnly SignedOn, SepaDebitSequence Sequence,
    string DebtorName, string DebtorIban, decimal Amount, string Concept);

public sealed record SepaDebitFile(
    string MessageId, DateTimeOffset CreatedAt, DateOnly CollectionDate,
    SepaParty Presenter, SepaParty Creditor, string CreditorIban, IReadOnlyList<SepaDebit> Debits);
