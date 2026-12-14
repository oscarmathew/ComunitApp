using ComunitApp.Application.Common;
using ComunitApp.Application.Communities;
using ComunitApp.Application.Identity;

namespace ComunitApp.Application.Finance;

public sealed record GroupCandidate(Guid Id, Guid BatchId, long Version, DateOnly Date, string Description,
    string? Emitter, string Amount, string? Hint, string? Guidance, bool Individual, bool PossibleMatch)
{
    public bool CanGroup => Amount.StartsWith('-') && !Individual && !PossibleMatch &&
        !Description.TrimStart().StartsWith("IMPAGADOS", StringComparison.OrdinalIgnoreCase);
}

public sealed record GroupSelection(Guid Id, long Version);
public sealed record GroupReviewInput(Guid RequestId, Guid CategoryId, GroupSelection[] Rows);

public interface IStatementGroupRepository
{
    Task<PageWindow<GroupCandidate>?> PendingAsync(Guid community, Guid account, Guid actor, int page, CancellationToken ct);
    Task<Outcome<int>> CreateAsync(Guid community, Guid account, Guid actor, GroupReviewInput input, DateTimeOffset at, CancellationToken ct);
}

public sealed class StatementGroupService(IStatementGroupRepository repository, ICommunityAccessPolicy access,
    ICurrentAccount current, TimeProvider time) : BaseLogic(current)
{
    public async Task<Outcome<PageWindow<GroupCandidate>>> PendingAsync(Guid community, Guid account, int page, CancellationToken ct)
    {
        if (CurrentUserId is not Guid actor || !await access.CanAdministerAsync(community, ct))
            return Outcome<PageWindow<GroupCandidate>>.Fail(Failure.NotFound);
        if (page is < 1 or > 1000000) return Outcome<PageWindow<GroupCandidate>>.Invalid("page", "page.invalid");
        var result = await repository.PendingAsync(community, account, actor, page, ct);
        return result is null ? Outcome<PageWindow<GroupCandidate>>.Fail(Failure.NotFound)
            : Outcome<PageWindow<GroupCandidate>>.Success(result);
    }

    public async Task<Outcome<int>> CreateAsync(Guid community, Guid account, GroupReviewInput input, CancellationToken ct)
    {
        if (CurrentUserId is not Guid actor || !await access.CanAdministerAsync(community, ct))
            return Outcome<int>.Fail(Failure.NotFound);
        if (input.RequestId == Guid.Empty || input.CategoryId == Guid.Empty || input.Rows is not { Length: >= 1 and <= 100 }
            || input.Rows.Any(r => r is null || r.Id == Guid.Empty || r.Version < 1)
            || input.Rows.DistinctBy(r => r.Id).Count() != input.Rows.Length)
            return Outcome<int>.Invalid("rows", "statement.group.invalid");
        return await repository.CreateAsync(community, account, actor, input, time.GetUtcNow(), ct);
    }
}
