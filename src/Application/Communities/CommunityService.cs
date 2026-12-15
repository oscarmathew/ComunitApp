using ComunitApp.Application.Common;
using ComunitApp.Application.Identity;
using ComunitApp.Domain.Communities;

namespace ComunitApp.Application.Communities;

public sealed class CommunityService(ICommunityRepository communities, ICurrentAccount current) : BaseLogic(current)
{
    public async Task<Outcome<IReadOnlyList<CommunitySummary>>> ListAsync(CancellationToken cancellationToken, PageQuery? page = null)
    {
        var account = await GetAccountAsync(cancellationToken);
        var invalidPage = Validation.Check<IReadOnlyList<CommunitySummary>, PageQuery>(new PageQueryValidator("name"), page ?? new());
        if (invalidPage is not null) return invalidPage;
        return account is null ? Outcome<IReadOnlyList<CommunitySummary>>.Fail(Failure.Unauthorized) :
            Outcome<IReadOnlyList<CommunitySummary>>.Success(await communities.ListAsync(
                account.Id, account.IsGlobalAdministrator, cancellationToken, page));
    }

    public async Task<Outcome<CommunityDetails>> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var account = await GetAccountAsync(cancellationToken);
        if (account is null) return Outcome<CommunityDetails>.Fail(Failure.Unauthorized);
        var community = await communities.GetAsync(id, account.Id, account.IsGlobalAdministrator, cancellationToken);
        return community is null ? Outcome<CommunityDetails>.Fail(Failure.NotFound) :
            Outcome<CommunityDetails>.Success(community);
    }

    public async Task<Outcome<CommunityDetails>> CreateAsync(CommunityInput input, CancellationToken cancellationToken)
    {
        var account = await GetAccountAsync(cancellationToken);
        if (account?.IsGlobalAdministrator != true) return Outcome<CommunityDetails>.Fail(Failure.Forbidden);
        var invalid = Validation.Check<CommunityDetails, CommunityInput>(new CommunityInputValidator(), input);
        if (invalid is not null) return invalid;
        var community = new Community(Guid.NewGuid(), input.Name.Trim(), input.TimeZoneId);
        await communities.AddAsync(community, new CommunitySetup(community.Id), cancellationToken);
        return Outcome<CommunityDetails>.Success(new(community.Id, community.Name, community.TimeZoneId,
            CanInvite: true, SetupStatus: CommunitySetupStatus.Configuring));
    }

    public async Task<Outcome<CommunityDetails>> UpdateAsync(Guid id, CommunityInput input, CancellationToken cancellationToken)
    {
        if (!CurrentUserId.HasValue) return Outcome<CommunityDetails>.Fail(Failure.Unauthorized);
        var invalid = Validation.Check<CommunityDetails, CommunityInput>(new CommunityInputValidator(), input);
        if (invalid is not null) return invalid;
        var status = await communities.UpdateAsAdministratorAsync(id, CurrentUserId.Value,
            input with { Name = input.Name.Trim() }, cancellationToken);
        return status switch
        {
            WriteStatus.Updated => Outcome<CommunityDetails>.Success(new(id, input.Name.Trim(), input.TimeZoneId, input.Version + 1)),
            WriteStatus.Conflict => Outcome<CommunityDetails>.Fail(Failure.Conflict),
            _ => Outcome<CommunityDetails>.Fail(Failure.NotFound),
        };
    }

}
