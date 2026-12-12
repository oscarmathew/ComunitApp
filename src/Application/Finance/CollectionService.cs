using ComunitApp.Application.Common;
using ComunitApp.Application.Identity;

namespace ComunitApp.Application.Finance;

public sealed record StatementCredit(Guid Community, Guid Batch, Guid Row);
public sealed record ReceiptCandidate(Guid Id, Guid PropertyId, string Kind, int Version,
    string PropertyName, string PayerName, DateOnly DueDate, string Amount, string? Reference);

public interface ICollectionRepository
{
    Task<Outcome<PageWindow<ReceiptCandidate>>> CandidatesAsync(StatementCredit credit, Guid actor, PageQuery page, CancellationToken ct);
}

public sealed class CollectionService(ICurrentAccount current, ICollectionRepository repository) : BaseLogic(current)
{
    public Task<Outcome<PageWindow<ReceiptCandidate>>> CandidatesAsync(StatementCredit credit, PageQuery page, CancellationToken ct)
    {
        if (CurrentUserId is not Guid actor)
            return Task.FromResult(Outcome<PageWindow<ReceiptCandidate>>.Fail(Failure.Unauthorized));
        var invalid = Validation.Check<PageWindow<ReceiptCandidate>, PageQuery>(new PageQueryValidator(), page);
        return invalid is null ? repository.CandidatesAsync(credit, actor, page, ct) : Task.FromResult(invalid);
    }
}
