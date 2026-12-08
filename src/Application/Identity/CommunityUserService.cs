using ComunitApp.Application.Common;
using ComunitApp.Application.Communities;
namespace ComunitApp.Application.Identity;

public sealed class CommunityUserService(ICommunityUserRepository repository, ICommunityAccessPolicy access, ICurrentAccount current, TimeProvider time) : BaseLogic(current)
{
    private Task<bool> Allowed(Guid community, CancellationToken ct) => CurrentUserId.HasValue ? access.CanAdministerAsync(community, ct) : Task.FromResult(false);
    public async Task<Outcome<PageWindow<CommunityUserDetails>>> ListAsync(Guid community, PageQuery page, CancellationToken ct)
    {
        if (!await Allowed(community, ct)) return Outcome<PageWindow<CommunityUserDetails>>.Fail(Failure.NotFound);
        var invalid = Validation.Check<PageWindow<CommunityUserDetails>, PageQuery>(new PageQueryValidator("name"), page);
        if (invalid is not null) return invalid;
        return Outcome<PageWindow<CommunityUserDetails>>.Success(PageWindow<CommunityUserDetails>.From(await repository.ListAsync(community, CurrentUserId!.Value, page with { IncludeNext = true }, ct), page.Page, page.PageSize));
    }
    public async Task<Outcome<CommunityUserDetails>> GetAsync(Guid community, Guid person, CancellationToken ct)
    {
        if (!await Allowed(community, ct)) return Outcome<CommunityUserDetails>.Fail(Failure.NotFound);
        var result = await repository.GetAsync(community, person, CurrentUserId!.Value, ct);
        return result is null ? Outcome<CommunityUserDetails>.Fail(Failure.NotFound) : Outcome<CommunityUserDetails>.Success(result);
    }
    public async Task<Outcome<bool>> ChangeAsync(Guid community, Guid person, CommunityUserChange input, CancellationToken ct)
    {
        if (!await Allowed(community, ct)) return Outcome<bool>.Fail(Failure.NotFound);
        var invalid = Validation.Check<bool, CommunityUserChange>(new CommunityUserChangeValidator(), input);
        if (invalid is not null) return invalid;
        // Community administrators cannot change roles; the platform has a separate use case.
        if (input.Administrator.HasValue) return Outcome<bool>.Invalid("administrator", "communityAccess.role.unavailable");
        return Result(await repository.ChangeAsync(community, person, CurrentUserId!.Value, input, time.GetUtcNow(), ct));
    }
    public async Task<Outcome<bool>> RevokeAsync(Guid community, Guid person, Guid invitation, InvitationRevoke input, CancellationToken ct)
    {
        if (!await Allowed(community, ct)) return Outcome<bool>.Fail(Failure.NotFound);
        var invalid = Validation.Check<bool, InvitationRevoke>(new InvitationRevokeValidator(), input);
        return invalid ?? Result(await repository.RevokeInvitationAsync(community, person, invitation, CurrentUserId!.Value, input, time.GetUtcNow(), ct));
    }
    public async Task<Outcome<PageWindow<CommunityAccessHistory>>> HistoryAsync(Guid community, Guid person, PageQuery page, CancellationToken ct)
    {
        if ((await GetAsync(community, person, ct)).Error is not null) return Outcome<PageWindow<CommunityAccessHistory>>.Fail(Failure.NotFound);
        var invalid = Validation.Check<PageWindow<CommunityAccessHistory>, PageQuery>(new PageQueryValidator(), page);
        if (invalid is not null) return invalid;
        return Outcome<PageWindow<CommunityAccessHistory>>.Success(PageWindow<CommunityAccessHistory>.From(await repository.HistoryAsync(community, person, CurrentUserId!.Value, page with { IncludeNext = true }, ct), page.Page, page.PageSize));
    }
    private static Outcome<bool> Result(WriteStatus status) => status switch
    {
        WriteStatus.Updated => Outcome<bool>.Success(true),
        WriteStatus.Conflict => Outcome<bool>.Fail(Failure.Conflict),
        _ => Outcome<bool>.Fail(Failure.NotFound),
    };
}
