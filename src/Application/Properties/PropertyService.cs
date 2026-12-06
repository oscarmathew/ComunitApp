using ComunitApp.Application.Common;
using ComunitApp.Application.Communities;
using ComunitApp.Application.Identity;
using ComunitApp.Domain.Communities;

namespace ComunitApp.Application.Properties;

public sealed class PropertyService(IPropertyRepository properties, ICommunityAccessPolicy access, ICurrentAccount current) : BaseLogic(current)
{
    public async Task<Outcome<IReadOnlyList<PropertyDetails>>> ListAsync(Guid communityId, CancellationToken cancellationToken, PageQuery? page = null)
    {
        if (!await access.CanReadAsync(communityId, cancellationToken))
            return Outcome<IReadOnlyList<PropertyDetails>>.Fail(Failure.NotFound);
        var invalidPage = Validation.Check<IReadOnlyList<PropertyDetails>, PageQuery>(new PageQueryValidator("name", "kind"), page ?? new());
        if (invalidPage is not null) return invalidPage;
        return Outcome<IReadOnlyList<PropertyDetails>>.Success(await properties.ListAsync(communityId, cancellationToken, page));
    }

    public async Task<Outcome<PropertyDetails>> GetAsync(Guid communityId, Guid propertyId, CancellationToken cancellationToken)
    {
        if (!await access.CanReadAsync(communityId, cancellationToken)) return Outcome<PropertyDetails>.Fail(Failure.NotFound);
        var property = await properties.GetAsync(communityId, propertyId, cancellationToken);
        return property is null ? Outcome<PropertyDetails>.Fail(Failure.NotFound) : Outcome<PropertyDetails>.Success(property);
    }

    public async Task<Outcome<PropertyDetails>> CreateAsync(Guid communityId, PropertyInput input, CancellationToken cancellationToken)
    {
        if (!CurrentUserId.HasValue || !await access.CanAdministerAsync(communityId, cancellationToken))
            return Outcome<PropertyDetails>.Fail(Failure.NotFound);
        var invalid = Validation.Check<PropertyDetails, PropertyInput>(new PropertyInputValidator(), input);
        if (invalid is not null) return invalid;
        var property = new Property(communityId, Guid.NewGuid(), input.Name.Trim(), Enum.Parse<PropertyKind>(input.Kind));
        if (!await properties.AddAsAdministratorAsync(property, CurrentUserId.Value, cancellationToken))
            return Outcome<PropertyDetails>.Fail(Failure.NotFound);
        return Outcome<PropertyDetails>.Success(new(property.Id, property.Name, property.Kind.ToString(), property.Version));
    }

    public async Task<Outcome<PropertyDetails>> UpdateAsync(Guid communityId, Guid propertyId,
        PropertyInput input, CancellationToken cancellationToken)
    {
        var invalid = Validation.Check<PropertyDetails, PropertyInput>(new PropertyInputValidator(), input);
        if (invalid is not null) return invalid;
        if (!CurrentUserId.HasValue) return Outcome<PropertyDetails>.Fail(Failure.Unauthorized);
        var status = await properties.UpdateAsAdministratorAsync(communityId, propertyId, CurrentUserId.Value,
            input with { Name = input.Name.Trim() }, cancellationToken);
        return status switch
        {
            WriteStatus.Updated => Outcome<PropertyDetails>.Success(new(propertyId, input.Name.Trim(), input.Kind, input.Version + 1)),
            WriteStatus.Conflict => Outcome<PropertyDetails>.Fail(Failure.Conflict),
            _ => Outcome<PropertyDetails>.Fail(Failure.NotFound),
        };
    }

}
