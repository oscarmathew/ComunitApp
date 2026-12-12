using ComunitApp.Application.Common;
using ComunitApp.Application.Identity;
using ComunitApp.Domain.Assessments;
using ComunitApp.Domain.Expenses;

namespace ComunitApp.Application.Assessments;

public sealed record ReceiptInput(string Reference, DateOnly DueDate, string Amount, Guid OwnershipId, int ExpectedVersion, string? Reason);
public sealed record InstallmentPayerInput(Guid OwnershipId);
public sealed record ReceiptRow(Guid Id, string Reference, DateOnly DueDate, string Amount, Guid OwnershipId, string PayerName, int Version, string? Reason, string? Remaining = null);
public interface IReceiptRepository
{
    Task<Outcome<ReceiptRow>> IssueInstallmentAsync(Guid community, Guid property, Guid agreement, int number, Guid ownershipId, Guid actor, CancellationToken ct);
    Task<Dictionary<Guid, List<OwnershipPeriod>>> OptionsForPropertiesAsync(Guid community,
        IReadOnlyList<Guid> properties, Guid actor, DateOnly due, CancellationToken ct);
    Task<List<OwnershipPeriod>?> OptionsAsync(Guid community, Guid property, Guid actor, DateOnly due, CancellationToken ct);
    Task<List<ReceiptRow>?> ListAsync(Guid community, Guid property, Guid actor, CancellationToken ct);
    Task<Outcome<ReceiptRow>> RecordAsync(Guid community, Guid property, Guid actor, Guid? receipt, ReceiptInput input, CancellationToken ct);
}

public sealed class ReceiptService(ICurrentAccount account, IReceiptRepository repository) : BaseLogic(account)
{
    public Task<Outcome<ReceiptRow>> IssueInstallmentAsync(Guid community, Guid property, Guid agreement, int number, Guid ownershipId, CancellationToken ct)
    {
        if (CurrentUserId is not Guid actor) return Task.FromResult(Outcome<ReceiptRow>.Fail(Failure.Unauthorized));
        if (number < 1 || ownershipId == Guid.Empty) return Task.FromResult(Outcome<ReceiptRow>.Fail(Failure.Invalid));
        return repository.IssueInstallmentAsync(community, property, agreement, number, ownershipId, actor, ct);
    }

    public async Task<Outcome<List<OwnershipPeriod>>> OptionsAsync(Guid community, Guid property, DateOnly due, CancellationToken ct)
    {
        if (CurrentUserId is not Guid actor) return Outcome<List<OwnershipPeriod>>.Fail(Failure.Unauthorized);
        if (due == default) return Outcome<List<OwnershipPeriod>>.Fail(Failure.Invalid);
        var rows = await repository.OptionsAsync(community, property, actor, due, ct);
        return rows is null ? Outcome<List<OwnershipPeriod>>.Fail(Failure.NotFound) : Outcome<List<OwnershipPeriod>>.Success(rows);
    }
    public async Task<Outcome<List<ReceiptRow>>> ListAsync(Guid community, Guid property, CancellationToken ct)
    {
        if (CurrentUserId is not Guid actor) return Outcome<List<ReceiptRow>>.Fail(Failure.Unauthorized);
        var rows = await repository.ListAsync(community, property, actor, ct);
        return rows is null ? Outcome<List<ReceiptRow>>.Fail(Failure.NotFound) : Outcome<List<ReceiptRow>>.Success(rows);
    }
    public Task<Outcome<ReceiptRow>> RecordAsync(Guid community, Guid property, Guid? receipt, ReceiptInput input, CancellationToken ct)
    {
        if (CurrentUserId is not Guid actor) return Task.FromResult(Outcome<ReceiptRow>.Fail(Failure.Unauthorized));
        if (string.IsNullOrWhiteSpace(input.Reference) || input.Reference.Trim().Length > 200 ||
            input.DueDate == default || !EuroMoney.TryParse(input.Amount, out _) || input.OwnershipId == Guid.Empty ||
            (receipt is null ? input.ExpectedVersion != 0 : input.ExpectedVersion is <= 0 or int.MaxValue ||
                string.IsNullOrWhiteSpace(input.Reason) || input.Reason.Trim().Length > 1000))
            return Task.FromResult(Outcome<ReceiptRow>.Fail(Failure.Invalid));
        return repository.RecordAsync(community, property, actor, receipt, input, ct);
    }
}
