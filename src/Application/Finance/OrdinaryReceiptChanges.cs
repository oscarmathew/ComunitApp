using ComunitApp.Application.Common;
using ComunitApp.Application.Identity;

namespace ComunitApp.Application.Finance;

public sealed record OrdinaryChangeInput(Guid RequestId, int Version, string Action, Guid? OwnershipId, string Reason);
public sealed record OrdinaryRevision(int Version, string Action, string PayerName, string? Reason, Guid Actor, DateTimeOffset RecordedAt);
public sealed record OrdinaryPayerOption(Guid Id, string Name, DateOnly From, DateOnly? To);
public sealed record OrdinaryReview(int Version, bool Cancelled, bool Blocked, Guid OwnershipId, string PayerName,
    DateOnly DueDate, string Amount, string PropertyName, IReadOnlyList<OrdinaryPayerOption> Options, IReadOnlyList<OrdinaryRevision> History);

public interface IOrdinaryChangeRepository
{
    Task<OrdinaryReview?> ReadAsync(Guid community, Guid id, Guid actor, CancellationToken ct);
    Task<Outcome<int>> ChangeAsync(Guid community, Guid id, Guid actor, OrdinaryChangeInput input, CancellationToken ct);
}

public sealed class OrdinaryChangeService(ICurrentAccount current, IOrdinaryChangeRepository repository) : BaseLogic(current)
{
    public async Task<Outcome<OrdinaryReview>> ReviewAsync(Guid community, Guid id, CancellationToken ct)
    {
        if (CurrentUserId is not Guid actor) return Outcome<OrdinaryReview>.Fail(Failure.Unauthorized);
        var review = await repository.ReadAsync(community, id, actor, ct);
        return review is null ? Outcome<OrdinaryReview>.Fail(Failure.NotFound) : Outcome<OrdinaryReview>.Success(review);
    }

    public Task<Outcome<int>> ChangeAsync(Guid community, Guid id, OrdinaryChangeInput input, CancellationToken ct)
    {
        if (CurrentUserId is not Guid actor) return Task.FromResult(Outcome<int>.Fail(Failure.Unauthorized));
        if (input.RequestId == Guid.Empty || input.Version is < 1 or int.MaxValue ||
            input.Action is not ("Correct" or "Cancel" or "Reissue") ||
            (input.Action == "Cancel") != (input.OwnershipId is null) || input.OwnershipId == Guid.Empty ||
            string.IsNullOrWhiteSpace(input.Reason) || input.Reason.Length > 1000)
            return Task.FromResult(Outcome<int>.Invalid("change", "receipt.change.invalid"));
        return repository.ChangeAsync(community, id, actor, input with { Reason = input.Reason.Trim() }, ct);
    }
}
