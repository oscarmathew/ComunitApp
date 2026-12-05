using ComunitApp.Application.Common;
using ComunitApp.Application.Communities;
using ComunitApp.Application.Identity;
using ComunitApp.Domain.Communities;

namespace ComunitApp.Application.Properties;

public sealed class PropertyService(IPropertyRepository properties, ICommunityRepository communities, ICurrentAccount current) : BaseLogic(current)
{
    private async Task<bool> CanReadAsync(Guid communityId, CancellationToken cancellationToken)
    {
        var account = await GetAccountAsync(cancellationToken);
        return account is not null && await communities.GetAsync(
            communityId, account.Id, account.IsGlobalAdministrator, cancellationToken) is not null;
    }

    public async Task<Outcome<IReadOnlyList<PropertyDetails>>> ListAsync(Guid communityId, CancellationToken cancellationToken)
    {
        if (!await CanReadAsync(communityId, cancellationToken))
            return Outcome<IReadOnlyList<PropertyDetails>>.Fail(Failure.NotFound);
        return Outcome<IReadOnlyList<PropertyDetails>>.Success(await properties.ListAsync(communityId, cancellationToken));
    }

    public async Task<Outcome<PropertyDetails>> GetAsync(Guid communityId, Guid propertyId, CancellationToken cancellationToken)
    {
        if (!await CanReadAsync(communityId, cancellationToken)) return Outcome<PropertyDetails>.Fail(Failure.NotFound);
        var property = await properties.GetAsync(communityId, propertyId, cancellationToken);
        return property is null ? Outcome<PropertyDetails>.Fail(Failure.NotFound) : Outcome<PropertyDetails>.Success(property);
    }

    public async Task<Outcome<PropertyDetails>> CreateAsync(Guid communityId, PropertyInput input, CancellationToken cancellationToken)
    {
        if (!CurrentUserId.HasValue || !await communities.IsAdministratorAsync(
                communityId, CurrentUserId.Value, cancellationToken))
            return Outcome<PropertyDetails>.Fail(Failure.NotFound);
        if (!Valid(input)) return Outcome<PropertyDetails>.Fail(Failure.Invalid);
        var property = new Property
        {
            CommunityId = communityId, Id = Guid.NewGuid(), Name = input.Name.Trim(), Kind = input.Kind,
        };
        await properties.AddAsync(property, cancellationToken);
        return Outcome<PropertyDetails>.Success(new(property.Id, property.Name, property.Kind));
    }

    public async Task<Outcome<PropertyDetails>> UpdateAsync(Guid communityId, Guid propertyId,
        PropertyInput input, CancellationToken cancellationToken)
    {
        if (!Valid(input)) return Outcome<PropertyDetails>.Fail(Failure.Invalid);
        if (!CurrentUserId.HasValue) return Outcome<PropertyDetails>.Fail(Failure.Unauthorized);
        return await properties.UpdateAsAdministratorAsync(communityId, propertyId, CurrentUserId.Value,
            input with { Name = input.Name.Trim() }, cancellationToken)
            ? Outcome<PropertyDetails>.Success(new(propertyId, input.Name.Trim(), input.Kind))
            : Outcome<PropertyDetails>.Fail(Failure.NotFound);
    }

    private static bool Valid(PropertyInput input) => !string.IsNullOrWhiteSpace(input.Name) &&
        input.Name.Trim().Length <= 100 && input.Kind is "Residential" or "Commercial";
}
