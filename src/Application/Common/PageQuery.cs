using FluentValidation;

namespace ComunitApp.Application.Common;

public sealed record PageQuery(int Page = 1, int PageSize = 50, string? Search = null, string? SortBy = null, bool Descending = false, bool IncludeNext = false)
{
    public int Limit => PageSize + (IncludeNext ? 1 : 0);
    public int Offset => (Page - 1) * PageSize;
}
public sealed class PageQueryValidator : AbstractValidator<PageQuery>
{
    public PageQueryValidator(params string[] allowedSorts)
    {
        RuleFor(input => input.Page).InclusiveBetween(1, 1000000).WithErrorCode("page.invalid");
        RuleFor(input => input.PageSize).InclusiveBetween(1, 100).WithErrorCode("pageSize.invalid");
        RuleFor(input => input.SortBy).Must(sort => sort is null || allowedSorts.Contains(sort)).WithErrorCode("sort.invalid");
        RuleFor(input => input.Search).MaximumLength(100).WithErrorCode("search.invalid");
    }
}

public enum WriteStatus { NotFound, Updated, Conflict }

public sealed record PageWindow<T>(IReadOnlyList<T> Items, int Page, int PageSize, bool HasNext)
{
    public static PageWindow<T> From(IReadOnlyList<T> rows, int page, int pageSize) => new(rows.Take(pageSize).ToArray(), page, pageSize, rows.Count > pageSize);
}
