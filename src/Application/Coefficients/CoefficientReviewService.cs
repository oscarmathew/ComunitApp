using ComunitApp.Application.Common;
using ComunitApp.Application.Communities;
using ComunitApp.Application.Identity;
using ComunitApp.Domain.Coefficients;

namespace ComunitApp.Application.Coefficients;

public sealed record CoefficientReviewRow(Guid Id, string Name, string Kind, string? Value);
public sealed record CoefficientReviewSnapshot(string Model, long PolicyVersion, long PropertyCount, long PendingCount,
    string Total, IReadOnlyList<CoefficientReviewRow> Rows);
public sealed record CoefficientReview(string Model, long PolicyVersion, long PropertyCount, long PendingCount,
    string Total, string Status, PageWindow<CoefficientReviewRow> Properties);
public interface ICoefficientReviewReader
{
    Task<CoefficientReviewSnapshot?> ReadAsAdministratorAsync(Guid communityId, Guid userId, PageQuery page, bool pendingOnly, CancellationToken cancellationToken);
}
public sealed class CoefficientReviewService(ICoefficientReviewReader reader, ICommunityAccessPolicy access, ICurrentAccount current) : BaseLogic(current)
{
    public async Task<Outcome<CoefficientReview>> GetAsync(Guid communityId, PageQuery page, bool pendingOnly, CancellationToken cancellationToken)
    {
        if (!CurrentUserId.HasValue) return Outcome<CoefficientReview>.Fail(Failure.Unauthorized);
        if (!await access.CanAdministerAsync(communityId, cancellationToken)) return Outcome<CoefficientReview>.Fail(Failure.NotFound);
        var invalid = Validation.Check<CoefficientReview, PageQuery>(new PageQueryValidator("name", "kind", "value", "status"), page);
        if (invalid is not null) return invalid;
        var snapshot = await reader.ReadAsAdministratorAsync(communityId, CurrentUserId.Value, page with { IncludeNext = true }, pendingOnly, cancellationToken);
        if (snapshot is null) return Outcome<CoefficientReview>.Fail(Failure.NotFound);
        var assessment = CoefficientSetAssessment.Evaluate(Enum.Parse<CoefficientModel>(snapshot.Model), snapshot.PolicyVersion,
            snapshot.PropertyCount, snapshot.PendingCount, snapshot.Total);
        return Outcome<CoefficientReview>.Success(new(snapshot.Model, snapshot.PolicyVersion, snapshot.PropertyCount,
            snapshot.PendingCount, assessment.Total, assessment.Status.ToString(), PageWindow<CoefficientReviewRow>.From(snapshot.Rows, page.Page, page.PageSize)));
    }
}
