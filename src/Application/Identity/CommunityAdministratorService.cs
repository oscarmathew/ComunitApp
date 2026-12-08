using ComunitApp.Application.Common;
using FluentValidation;

namespace ComunitApp.Application.Identity;

public sealed record CommunityAdministratorDetails(Guid PersonId, string PersonName, string? Email, bool Enabled, bool Administrator, long Version);
public sealed record CommunityAdministratorChange(long Version, bool Administrator, string Reason);
public interface ICommunityAdministratorRepository
{
    Task<IReadOnlyList<CommunityAdministratorDetails>> ListAsync(Guid community, Guid actor, PageQuery page, CancellationToken ct);
    Task<CommunityAdministratorDetails?> GetAsync(Guid community, Guid person, Guid actor, CancellationToken ct);
    Task<WriteStatus> ChangeAsync(Guid community, Guid person, Guid actor, CommunityAdministratorChange input, DateTimeOffset at, CancellationToken ct);
}
public sealed class CommunityAdministratorChangeValidator : AbstractValidator<CommunityAdministratorChange>
{
    public CommunityAdministratorChangeValidator()
    {
        RuleFor(x => x.Version).InclusiveBetween(1, long.MaxValue - 1).WithErrorCode("version.invalid");
        RuleFor(x => x.Reason).Must(x => !string.IsNullOrWhiteSpace(x) && x.Trim().Length <= 1000).WithErrorCode("communityAccess.reason.invalid");
    }
}
public sealed class CommunityAdministratorService(ICommunityAdministratorRepository repository, ICurrentAccount current, TimeProvider time) : BaseLogic(current)
{
    private async Task<bool> Allowed(CancellationToken ct) => (await GetAccountAsync(ct))?.IsGlobalAdministrator == true;
    public async Task<Outcome<PageWindow<CommunityAdministratorDetails>>> ListAsync(Guid community, PageQuery page, CancellationToken ct)
    {
        if (!await Allowed(ct)) return Outcome<PageWindow<CommunityAdministratorDetails>>.Fail(Failure.Forbidden);
        var invalid = Validation.Check<PageWindow<CommunityAdministratorDetails>, PageQuery>(new PageQueryValidator("name"), page);
        if (invalid is not null) return invalid;
        return Outcome<PageWindow<CommunityAdministratorDetails>>.Success(PageWindow<CommunityAdministratorDetails>.From(
            await repository.ListAsync(community, CurrentUserId!.Value, page with { IncludeNext = true }, ct), page.Page, page.PageSize));
    }
    public async Task<Outcome<CommunityAdministratorDetails>> GetAsync(Guid community, Guid person, CancellationToken ct)
    {
        if (!await Allowed(ct)) return Outcome<CommunityAdministratorDetails>.Fail(Failure.Forbidden);
        var item = await repository.GetAsync(community, person, CurrentUserId!.Value, ct);
        return item is null ? Outcome<CommunityAdministratorDetails>.Fail(Failure.NotFound) : Outcome<CommunityAdministratorDetails>.Success(item);
    }
    public async Task<Outcome<bool>> ChangeAsync(Guid community, Guid person, CommunityAdministratorChange input, CancellationToken ct)
    {
        if (!await Allowed(ct)) return Outcome<bool>.Fail(Failure.Forbidden);
        var invalid = Validation.Check<bool, CommunityAdministratorChange>(new CommunityAdministratorChangeValidator(), input);
        if (invalid is not null) return invalid;
        return await repository.ChangeAsync(community, person, CurrentUserId!.Value, input, time.GetUtcNow(), ct) switch
        {
            WriteStatus.Updated => Outcome<bool>.Success(true),
            WriteStatus.Conflict => Outcome<bool>.Fail(Failure.Conflict),
            _ => Outcome<bool>.Fail(Failure.NotFound),
        };
    }
}
