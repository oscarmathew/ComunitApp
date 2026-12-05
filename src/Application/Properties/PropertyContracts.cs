using ComunitApp.Domain.Communities;

namespace ComunitApp.Application.Properties;

public sealed record PropertyDetails(Guid Id, string Name, string Kind);
public sealed record PropertyInput(string Name, string Kind);
public interface IPropertyRepository
{
    Task<IReadOnlyList<PropertyDetails>> ListAsync(Guid communityId, CancellationToken cancellationToken);
    Task<PropertyDetails?> GetAsync(Guid communityId, Guid propertyId, CancellationToken cancellationToken);
    Task AddAsync(Property property, CancellationToken cancellationToken);
    Task<bool> UpdateAsAdministratorAsync(Guid communityId, Guid propertyId, Guid userId,
        PropertyInput input, CancellationToken cancellationToken);
}
