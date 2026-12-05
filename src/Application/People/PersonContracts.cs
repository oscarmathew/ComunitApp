using ComunitApp.Application.Common;
using ComunitApp.Domain.People;
using FluentValidation;

namespace ComunitApp.Application.People;

public sealed record PersonDetails(Guid Id, string Name, string? Email, long Version);
public sealed record PersonInput(string Name, string? Email, long Version = 1);

public sealed class PersonInputValidator : AbstractValidator<PersonInput>
{
    public PersonInputValidator()
    {
        RuleFor(input => input.Name).Must(Person.ValidName).WithErrorCode("person.name.invalid");
        RuleFor(input => input.Email).Must(Person.ValidEmail).WithErrorCode("person.email.invalid");
        RuleFor(input => input.Version).InclusiveBetween(1, long.MaxValue - 1).WithErrorCode("version.invalid");
    }
}

public interface IPersonRepository
{
    Task<IReadOnlyList<PersonDetails>> ListAsAdministratorAsync(Guid communityId, Guid userId,
        PageQuery page, CancellationToken cancellationToken);
    Task<PersonDetails?> GetAsAdministratorAsync(Guid communityId, Guid personId, Guid userId,
        CancellationToken cancellationToken);
    Task<bool> AddAsAdministratorAsync(Person person, Guid userId, CancellationToken cancellationToken);
    Task<WriteStatus> UpdateAsAdministratorAsync(Guid communityId, Guid personId, Guid userId,
        PersonInput input, CancellationToken cancellationToken);
}
