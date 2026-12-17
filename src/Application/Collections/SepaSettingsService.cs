using System.Text;
using ComunitApp.Application.Common;
using ComunitApp.Application.Communities;
using ComunitApp.Application.Identity;
using ComunitApp.Domain.Banking;

namespace ComunitApp.Application.Collections;

public sealed record SaveSepaSettings(
    int ExpectedVersion, Guid BankAccountId, string CreditorName, string CreditorIdentifier,
    string? PresenterName, string? PresenterIdentifier, string? Iban)
{
    public override string ToString() => nameof(SaveSepaSettings);
}

public sealed record SepaSettingsView(
    int Version, Guid? BankAccountId, string? BankAccountName, string? CreditorName, string? CreditorIdentifier,
    string? PresenterName, string? PresenterIdentifier, string? MaskedIban, Guid? UpdatedBy, DateTimeOffset? UpdatedAt)
{
    public static readonly SepaSettingsView NotConfigured = new(0, null, null, null, null, null, null, null, null, null);
}

public interface ISepaSettingsRepository
{
    Task<SepaSettingsView?> GetAsync(Guid community, Guid actor, CancellationToken ct);
    Task<Outcome<SepaSettingsView>> SaveAsync(Guid community, Guid actor, SaveSepaSettings input, DateTimeOffset now, CancellationToken ct);
}

public sealed class SepaSettingsService(
    ISepaSettingsRepository repository, ICommunityAccessPolicy access, ICurrentAccount current, TimeProvider time)
    : BaseLogic(current)
{
    public async Task<Outcome<SepaSettingsView>> GetAsync(Guid community, CancellationToken ct)
    {
        if (CurrentUserId is not Guid actor || !await access.CanAdministerAsync(community, ct))
            return Outcome<SepaSettingsView>.Fail(Failure.NotFound);
        return await repository.GetAsync(community, actor, ct) is { } view
            ? Outcome<SepaSettingsView>.Success(view)
            : Outcome<SepaSettingsView>.Fail(Failure.NotFound);
    }

    public async Task<Outcome<SepaSettingsView>> SaveAsync(Guid community, SaveSepaSettings input, CancellationToken ct)
    {
        if (CurrentUserId is not Guid actor || !await access.CanAdministerAsync(community, ct))
            return Outcome<SepaSettingsView>.Fail(Failure.NotFound);
        if (input.ExpectedVersion < 0)
            return Outcome<SepaSettingsView>.Invalid("expectedVersion", "sepa.settings.version.invalid");
        if (input.BankAccountId == Guid.Empty)
            return Outcome<SepaSettingsView>.Invalid("bankAccountId", "sepa.settings.account.required");
        var creditorName = Name(input.CreditorName);
        if (!IsValidName(creditorName))
            return Outcome<SepaSettingsView>.Invalid("creditorName", "sepa.settings.name.invalid");
        var creditorIdentifier = input.CreditorIdentifier?.Trim().ToUpperInvariant();
        if (!SpanishSepaData.IsPartyIdentifier(creditorIdentifier))
            return Outcome<SepaSettingsView>.Invalid("creditorIdentifier", "sepa.creditorIdentifier.invalid");

        var presenterName = Name(Optional(input.PresenterName));
        var presenterIdentifier = Optional(input.PresenterIdentifier)?.ToUpperInvariant();
        if ((presenterName is null) != (presenterIdentifier is null))
            return Outcome<SepaSettingsView>.Invalid("presenterIdentifier", "sepa.settings.presenter.incomplete");
        if (presenterName is not null && !IsValidName(presenterName))
            return Outcome<SepaSettingsView>.Invalid("presenterName", "sepa.settings.name.invalid");
        if (presenterIdentifier is not null && !SpanishSepaData.IsPartyIdentifier(presenterIdentifier))
            return Outcome<SepaSettingsView>.Invalid("presenterIdentifier", "sepa.creditorIdentifier.invalid");

        string? iban = null;
        if (!string.IsNullOrWhiteSpace(input.Iban))
        {
            iban = SpanishSepaData.NormalizeIban(input.Iban);
            if (iban is null || SpanishSepaData.HasUnsupportedCreditorBranch(iban))
                return Outcome<SepaSettingsView>.Invalid("iban", "sepa.iban.invalid");
        }

        return await repository.SaveAsync(community, actor, input with
        {
            CreditorName = creditorName!, CreditorIdentifier = creditorIdentifier!,
            PresenterName = presenterName, PresenterIdentifier = presenterIdentifier, Iban = iban
        }, time.GetUtcNow(), ct);
    }

    private static string? Optional(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string? Name(string? value) => value?.Trim().Normalize(NormalizationForm.FormC);

    // Both the stored text and the text written to the bank file must fit the column and the SEPA limit.
    private static bool IsValidName(string? value) =>
        value is { Length: <= SepaCreditorProfile.NameLength } &&
        SpanishSepaData.NormalizeText(value, SepaCreditorProfile.NameLength) is not null;
}
