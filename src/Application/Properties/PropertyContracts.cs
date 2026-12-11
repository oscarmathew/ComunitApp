using ComunitApp.Application.Common;
using ComunitApp.Domain.Communities;

namespace ComunitApp.Application.Properties;

public sealed record PropertyDetails(Guid Id, string Name, string Kind, long Version = 1, bool IsArchived = false);
public sealed record PropertyInput(string Name, string Kind, long Version = 1);
public enum PropertyWriteStatus { NotFound, Updated, Conflict, DuplicateName }

public interface IPropertyRepository
{
    Task<IReadOnlyList<PropertyDetails>> ListAsync(Guid communityId, CancellationToken cancellationToken, PageQuery? page = null, bool includeArchived = false);
    Task<PropertyDetails?> GetAsync(Guid communityId, Guid propertyId, CancellationToken cancellationToken);
    Task<PropertyWriteStatus> AddAsAdministratorAsync(Property property, Guid userId, CancellationToken cancellationToken);
    Task<PropertyWriteStatus> UpdateAsAdministratorAsync(Guid communityId, Guid propertyId, Guid userId,
        PropertyInput input, CancellationToken cancellationToken);
    Task<ArchiveStatus> SetArchivedAsAdministratorAsync(Guid communityId, Guid propertyId, Guid userId, bool archived,
        ArchiveInput input, DateTimeOffset at, CancellationToken cancellationToken);
}
