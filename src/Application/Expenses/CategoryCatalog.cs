using ComunitApp.Application.Common;
using ComunitApp.Application.Communities;
using ComunitApp.Application.Identity;
using ComunitApp.Domain.Expenses;

namespace ComunitApp.Application.Expenses;

public sealed record CatalogItem(Guid Id, Guid? GroupId, string Name, bool Active, long Version);
public sealed record CatalogChange(Guid? Id, Guid? GroupId, string Name, bool Active, long Version);
public sealed record LocalCategory(string Name, Guid? TemplateId);
public sealed record CatalogSnapshot(IReadOnlyList<CatalogItem> Items, IReadOnlyList<LocalCategory> Existing);
public sealed record CategoryCopy(string Name, Guid? TemplateId = null, long? Version = null, string? Description = null);
public sealed record CopyResult(int Created, int Skipped);

public interface ICategoryCatalog
{
    Task<CatalogSnapshot?> ReadAsync(Guid? community, Guid actor, CancellationToken ct);
    Task<Outcome<bool>> ChangeAsync(CatalogChange change, Guid actor, CancellationToken ct);
    Task<Outcome<CopyResult>> CopyAsync(Guid community, Guid actor, CategoryCopy[] copies, DateTimeOffset at, CancellationToken ct);
}

public interface ICategoryFileReader
{
    Task<IReadOnlyList<CategoryCopy>?> ReadAsync(Stream file, string extension, CancellationToken ct);
}

public sealed class CategoryCatalogService(ICategoryCatalog catalog, ICategoryFileReader reader, ICommunityAccessPolicy access,
    ICurrentAccount current, TimeProvider time) : BaseLogic(current)
{
    private async Task<bool> AllowedAsync(Guid? community, CancellationToken ct) =>
        community.HasValue ? await access.CanAdministerAsync(community.Value, ct) :
            (await GetAccountAsync(ct))?.IsGlobalAdministrator == true;

    public async Task<Outcome<CatalogSnapshot>> ReadAsync(Guid? community, CancellationToken ct)
    {
        if (CurrentUserId is not Guid actor || !await AllowedAsync(community, ct))
            return Outcome<CatalogSnapshot>.Fail(Failure.NotFound);
        var result = await catalog.ReadAsync(community, actor, ct);
        return result is null ? Outcome<CatalogSnapshot>.Fail(Failure.NotFound) : Outcome<CatalogSnapshot>.Success(result);
    }

    public async Task<Outcome<bool>> ChangeAsync(CatalogChange input, CancellationToken ct)
    {
        if (CurrentUserId is not Guid actor || !await AllowedAsync(null, ct)) return Outcome<bool>.Fail(Failure.Forbidden);
        if (!ExpenseCategory.ValidName(input.Name) || input.Id == Guid.Empty || input.GroupId == Guid.Empty ||
            (input.Id.HasValue ? input.Version < 1 : input.Version != 0))
            return Outcome<bool>.Invalid("template", "categoryTemplate.invalid");
        return await catalog.ChangeAsync(input with { Name = input.Name.Trim() }, actor, ct);
    }

    private static bool Valid(CategoryCopy? copy) => copy is not null && ExpenseCategory.ValidName(copy.Name) &&
        ExpenseCategory.ValidDescription(copy.Description) && copy.TemplateId != Guid.Empty &&
        (copy.TemplateId.HasValue ? copy.Version is > 0 : copy.Version is null);

    public async Task<Outcome<CopyResult>> CopyAsync(Guid community, CategoryCopy[] copies, CancellationToken ct)
    {
        if (CurrentUserId is not Guid actor || !await AllowedAsync(community, ct)) return Outcome<CopyResult>.Fail(Failure.NotFound);
        if (copies.Length is < 1 or > 200 || !copies.All(Valid))
            return Outcome<CopyResult>.Invalid("categories", "expenseCategory.details.invalid");
        return await catalog.CopyAsync(community, actor, copies, time.GetUtcNow(), ct);
    }

    public async Task<Outcome<IReadOnlyList<CategoryCopy>>> PreviewAsync(Guid community, Stream file, string extension, CancellationToken ct)
    {
        if (!CurrentUserId.HasValue || !await AllowedAsync(community, ct))
            return Outcome<IReadOnlyList<CategoryCopy>>.Fail(Failure.NotFound);
        var rows = await reader.ReadAsync(file, extension, ct);
        return rows is { Count: > 0 and <= 200 } && rows.All(Valid)
            ? Outcome<IReadOnlyList<CategoryCopy>>.Success(rows)
            : Outcome<IReadOnlyList<CategoryCopy>>.Invalid("file", "expenseCategory.file.invalid");
    }
}
