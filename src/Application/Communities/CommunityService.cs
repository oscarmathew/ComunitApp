using ComunitApp.Application.Common;
using ComunitApp.Application.Identity;
using ComunitApp.Domain.Communities;

namespace ComunitApp.Application.Communities;

public sealed class CommunityService(ICommunityRepository communities, ICurrentAccount current) : BaseLogic(current)
{
    public async Task<Outcome<IReadOnlyList<CommunitySummary>>> ListAsync(CancellationToken cancellationToken)
    {
        var account = await GetAccountAsync(cancellationToken);
        return account is null ? Outcome<IReadOnlyList<CommunitySummary>>.Fail(Failure.Unauthorized) :
            Outcome<IReadOnlyList<CommunitySummary>>.Success(await communities.ListAsync(
                account.Id, account.IsGlobalAdministrator, cancellationToken));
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
        if (!Valid(input)) return Invalid();
        var community = new Community { Id = Guid.NewGuid(), Name = input.Name.Trim(), TimeZoneId = input.TimeZoneId };
        await communities.AddAsync(community, cancellationToken);
        return Outcome<CommunityDetails>.Success(new(community.Id, community.Name, community.TimeZoneId));
    }

    public async Task<Outcome<CommunityDetails>> UpdateAsync(Guid id, CommunityInput input, CancellationToken cancellationToken)
    {
        if (!CurrentUserId.HasValue) return Outcome<CommunityDetails>.Fail(Failure.Unauthorized);
        if (!Valid(input)) return Invalid();
        return await communities.UpdateAsAdministratorAsync(id, CurrentUserId.Value,
            input with { Name = input.Name.Trim() }, cancellationToken)
            ? Outcome<CommunityDetails>.Success(new(id, input.Name.Trim(), input.TimeZoneId))
            : Outcome<CommunityDetails>.Fail(Failure.NotFound);
    }

    private static bool Valid(CommunityInput input) => !string.IsNullOrWhiteSpace(input.Name) &&
        input.Name.Trim().Length <= 200 && !string.IsNullOrWhiteSpace(input.TimeZoneId) &&
        input.TimeZoneId.Length <= 100 && TimeZoneInfo.TryFindSystemTimeZoneById(input.TimeZoneId, out _);

    private static Outcome<CommunityDetails> Invalid() => Outcome<CommunityDetails>.Invalid(
        "community", "A name and a valid time zone are required.");
}
