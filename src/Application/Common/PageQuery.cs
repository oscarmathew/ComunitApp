using FluentValidation;

namespace ComunitApp.Application.Common;

public sealed record PageQuery(int Page = 1, int PageSize = 50, string? Search = null)
{
    public int Offset => (Page - 1) * PageSize;
}
public sealed class PageQueryValidator : AbstractValidator<PageQuery>
{
    public PageQueryValidator()
    {
        RuleFor(input => input.Page).InclusiveBetween(1, 1000000).WithErrorCode("page.invalid");
        RuleFor(input => input.PageSize).InclusiveBetween(1, 100).WithErrorCode("pageSize.invalid");
        RuleFor(input => input.Search).MaximumLength(100).WithErrorCode("search.invalid");
    }
}

public enum WriteStatus { NotFound, Updated, Conflict }
