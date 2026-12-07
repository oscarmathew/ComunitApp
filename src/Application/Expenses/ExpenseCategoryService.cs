using ComunitApp.Application.Common;
using ComunitApp.Application.Communities;
using ComunitApp.Application.Identity;
using ComunitApp.Domain.Expenses;
using FluentValidation;
namespace ComunitApp.Application.Expenses;

public sealed record ExpenseCategoryDetails(Guid Id, string Name, string? Description, long Version);
public sealed record ExpenseCategoryHistory(Guid Id, string Name, string? Description, long Version, string Reason,
    Guid ChangedByUserId, string? ChangedByName, DateTimeOffset ChangedAt);
public sealed record ExpenseCategoryInput(string Name, string? Description, string Reason, long Version = 0);
public sealed class ExpenseCategoryInputValidator : AbstractValidator<ExpenseCategoryInput>
{
    public ExpenseCategoryInputValidator()
    {
        RuleFor(input => input.Name).Must(ExpenseCategory.ValidName).WithErrorCode("expenseCategory.name.invalid");
        RuleFor(input => input.Description).Must(ExpenseCategory.ValidDescription).WithErrorCode("expenseCategory.description.invalid");
        RuleFor(input => input.Reason).Must(ExpenseCategoryRevision.ValidReason).WithErrorCode("expenseCategory.reason.invalid");
        RuleFor(input => input.Version).InclusiveBetween(0, long.MaxValue - 1).WithErrorCode("version.invalid");
    }
}
public enum ExpenseCategoryWriteStatus { NotFound, Updated, Conflict, DuplicateName }
public interface IExpenseCategoryRepository
{
    Task<IReadOnlyList<ExpenseCategoryDetails>> ListAsAdministratorAsync(Guid communityId, Guid userId, PageQuery page, CancellationToken cancellationToken);
    Task<ExpenseCategoryDetails?> GetAsAdministratorAsync(Guid communityId, Guid categoryId, Guid userId, CancellationToken cancellationToken);
    Task<IReadOnlyList<ExpenseCategoryHistory>> HistoryAsAdministratorAsync(Guid communityId, Guid categoryId, Guid userId, PageQuery page, CancellationToken cancellationToken);
    Task<ExpenseCategoryWriteStatus> CreateAsAdministratorAsync(ExpenseCategory category, ExpenseCategoryRevision revision, Guid userId, CancellationToken cancellationToken);
    Task<ExpenseCategoryWriteStatus> UpdateAsAdministratorAsync(ExpenseCategoryRevision revision, long expectedVersion, Guid userId, CancellationToken cancellationToken);
}
public sealed class ExpenseCategoryService(IExpenseCategoryRepository categories, ICommunityAccessPolicy access,
    ICurrentAccount current, TimeProvider time) : BaseLogic(current)
{
    public async Task<Outcome<PageWindow<ExpenseCategoryDetails>>> ListAsync(Guid communityId, PageQuery page, CancellationToken cancellationToken)
    {
        if (!CurrentUserId.HasValue || !await access.CanAdministerAsync(communityId, cancellationToken)) return Outcome<PageWindow<ExpenseCategoryDetails>>.Fail(Failure.NotFound);
        var invalid = Validation.Check<PageWindow<ExpenseCategoryDetails>, PageQuery>(new PageQueryValidator("name"), page);
        if (invalid is not null) return invalid;
        return Outcome<PageWindow<ExpenseCategoryDetails>>.Success(PageWindow<ExpenseCategoryDetails>.From(await categories.ListAsAdministratorAsync(
            communityId, CurrentUserId.Value, page with { IncludeNext = true }, cancellationToken), page.Page, page.PageSize));
    }
    public async Task<Outcome<ExpenseCategoryDetails>> GetAsync(Guid communityId, Guid categoryId, CancellationToken cancellationToken)
    {
        if (!CurrentUserId.HasValue) return Outcome<ExpenseCategoryDetails>.Fail(Failure.Unauthorized);
        var category = await categories.GetAsAdministratorAsync(communityId, categoryId, CurrentUserId.Value, cancellationToken);
        return category is null ? Outcome<ExpenseCategoryDetails>.Fail(Failure.NotFound) : Outcome<ExpenseCategoryDetails>.Success(category);
    }
    public async Task<Outcome<PageWindow<ExpenseCategoryHistory>>> HistoryAsync(Guid communityId, Guid categoryId, PageQuery page, CancellationToken cancellationToken)
    {
        if (!CurrentUserId.HasValue || await categories.GetAsAdministratorAsync(communityId, categoryId, CurrentUserId.Value, cancellationToken) is null)
            return Outcome<PageWindow<ExpenseCategoryHistory>>.Fail(Failure.NotFound);
        var invalid = Validation.Check<PageWindow<ExpenseCategoryHistory>, PageQuery>(new PageQueryValidator(), page);
        if (invalid is not null) return invalid;
        return Outcome<PageWindow<ExpenseCategoryHistory>>.Success(PageWindow<ExpenseCategoryHistory>.From(await categories.HistoryAsAdministratorAsync(
            communityId, categoryId, CurrentUserId.Value, page with { IncludeNext = true }, cancellationToken), page.Page, page.PageSize));
    }
    public async Task<Outcome<ExpenseCategoryDetails>> CreateAsync(Guid communityId, ExpenseCategoryInput input, CancellationToken cancellationToken)
    {
        if (!CurrentUserId.HasValue || !await access.CanAdministerAsync(communityId, cancellationToken)) return Outcome<ExpenseCategoryDetails>.Fail(Failure.NotFound);
        var invalid = Validation.Check<ExpenseCategoryDetails, ExpenseCategoryInput>(new ExpenseCategoryInputValidator(), input);
        if (invalid is not null) return invalid;
        if (input.Version != 0) return Outcome<ExpenseCategoryDetails>.Invalid("version", "version.invalid");
        var category = new ExpenseCategory(communityId, Guid.NewGuid(), input.Name, input.Description);
        var revision = new ExpenseCategoryRevision(communityId, category.Id, Guid.NewGuid(), 1, category.Name, category.Description, input.Reason, CurrentUserId.Value, time.GetUtcNow());
        var status = await categories.CreateAsAdministratorAsync(category, revision, CurrentUserId.Value, cancellationToken);
        return status switch { ExpenseCategoryWriteStatus.Updated => Outcome<ExpenseCategoryDetails>.Success(new(category.Id, category.Name, category.Description, 1)),
            ExpenseCategoryWriteStatus.DuplicateName => Outcome<ExpenseCategoryDetails>.Invalid("name", "expenseCategory.name.duplicate"),
            ExpenseCategoryWriteStatus.Conflict => Outcome<ExpenseCategoryDetails>.Fail(Failure.Conflict), _ => Outcome<ExpenseCategoryDetails>.Fail(Failure.NotFound) };
    }
    public async Task<Outcome<bool>> UpdateAsync(Guid communityId, Guid categoryId, ExpenseCategoryInput input, CancellationToken cancellationToken)
    {
        if (!CurrentUserId.HasValue) return Outcome<bool>.Fail(Failure.Unauthorized);
        var category = await categories.GetAsAdministratorAsync(communityId, categoryId, CurrentUserId.Value, cancellationToken);
        if (category is null) return Outcome<bool>.Fail(Failure.NotFound);
        var invalid = Validation.Check<bool, ExpenseCategoryInput>(new ExpenseCategoryInputValidator(), input);
        if (invalid is not null) return invalid;
        if (input.Version != category.Version) return Outcome<bool>.Fail(Failure.Conflict);
        if (category.Name == input.Name.Trim() && category.Description == ExpenseCategory.NormalizeDescription(input.Description))
            return Outcome<bool>.Invalid("name", "expenseCategory.unchanged");
        var revision = new ExpenseCategoryRevision(communityId, categoryId, Guid.NewGuid(), input.Version + 1, input.Name, input.Description, input.Reason, CurrentUserId.Value, time.GetUtcNow());
        return await categories.UpdateAsAdministratorAsync(revision, input.Version, CurrentUserId.Value, cancellationToken) switch
        { ExpenseCategoryWriteStatus.Updated => Outcome<bool>.Success(true), ExpenseCategoryWriteStatus.DuplicateName => Outcome<bool>.Invalid("name", "expenseCategory.name.duplicate"), ExpenseCategoryWriteStatus.Conflict => Outcome<bool>.Fail(Failure.Conflict), _ => Outcome<bool>.Fail(Failure.NotFound) };
    }
}
