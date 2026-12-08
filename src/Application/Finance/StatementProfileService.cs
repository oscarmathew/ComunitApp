using ComunitApp.Application.Banking;
using ComunitApp.Application.Common;
using ComunitApp.Application.Communities;
using ComunitApp.Application.Identity;
using ComunitApp.Domain.Banking;
using FluentValidation;

namespace ComunitApp.Application.Finance;

public sealed record StatementProfileInput(Guid RequestId, string Name, StatementMapping? Mapping);
public sealed record StatementProfileSummary(Guid Id, string Name);
public sealed record StatementProfileDetails(Guid Id, string Name, StatementMapping Mapping, string Currency,
    int FormatVersion, Guid CreatedByUserId, DateTimeOffset CreatedAt);
public interface IStatementProfileRepository
{
    Task<IReadOnlyList<StatementProfileSummary>> ListAsync(Guid community, Guid account, Guid user, PageQuery page, CancellationToken ct);
    Task<StatementProfileDetails?> GetAsync(Guid community, Guid account, Guid id, Guid user, CancellationToken ct);
    Task<FinancialWrite<StatementProfileDetails>> CreateAsync(StatementImportProfile profile, CancellationToken ct);
}
public sealed class StatementProfileInputValidator : AbstractValidator<StatementProfileInput>
{
    public StatementProfileInputValidator()
    {
        RuleFor(x => x.RequestId).NotEmpty().WithErrorCode("request.id.invalid");
        RuleFor(x => x.Name).Must(BankAccount.ValidName).WithErrorCode("statement.profile.name.invalid");
        RuleFor(x => x.Mapping).Must(mapping => mapping is not null && mapping.IsValid()).WithErrorCode("statement.mapping.invalid");
    }
}
public sealed class StatementProfileService(IStatementProfileRepository repository, IBankAccountRepository accounts,
    ICurrentAccount current, TimeProvider time) : BaseLogic(current)
{
    private async Task<bool> CanAccessAsync(Guid community, Guid account, CancellationToken ct) =>
        CurrentUserId.HasValue && await accounts.GetAsync(community, account, CurrentUserId.Value, ct) is not null;

    public async Task<Outcome<PageWindow<StatementProfileSummary>>> ListAsync(Guid community, Guid account, PageQuery page, CancellationToken ct)
    {
        if (!await CanAccessAsync(community, account, ct)) return Outcome<PageWindow<StatementProfileSummary>>.Fail(Failure.NotFound);
        var invalid = Validation.Check<PageWindow<StatementProfileSummary>, PageQuery>(new PageQueryValidator("name"), page);
        if (invalid is not null) return invalid;
        var items = await repository.ListAsync(community, account, CurrentUserId!.Value, page with { IncludeNext = true }, ct);
        return Outcome<PageWindow<StatementProfileSummary>>.Success(PageWindow<StatementProfileSummary>.From(items, page.Page, page.PageSize));
    }
    public async Task<Outcome<StatementProfileDetails>> GetAsync(Guid community, Guid account, Guid id, CancellationToken ct)
    {
        if (!await CanAccessAsync(community, account, ct)) return Outcome<StatementProfileDetails>.Fail(Failure.NotFound);
        var result = await repository.GetAsync(community, account, id, CurrentUserId!.Value, ct);
        return result is null ? Outcome<StatementProfileDetails>.Fail(Failure.NotFound) : Outcome<StatementProfileDetails>.Success(result);
    }
    public async Task<Outcome<StatementProfileDetails>> CreateAsync(Guid community, Guid account, StatementProfileInput input, CancellationToken ct)
    {
        if (!await CanAccessAsync(community, account, ct)) return Outcome<StatementProfileDetails>.Fail(Failure.NotFound);
        var invalid = Validation.Check<StatementProfileDetails, StatementProfileInput>(new StatementProfileInputValidator(), input);
        if (invalid is not null) return invalid;
        var profile = new StatementImportProfile(community, account, input.RequestId, input.Name,
            input.Mapping!.ToLayout(), CurrentUserId!.Value, time.GetUtcNow());
        var result = await repository.CreateAsync(profile, ct);
        return result.Status switch
        {
            FinancialWriteStatus.Written or FinancialWriteStatus.Existing => Outcome<StatementProfileDetails>.Success(result.Value!),
            FinancialWriteStatus.DuplicateName => Outcome<StatementProfileDetails>.Invalid("name", "statement.profile.name.duplicate"),
            FinancialWriteStatus.Conflict => Outcome<StatementProfileDetails>.Fail(Failure.Conflict),
            _ => Outcome<StatementProfileDetails>.Fail(Failure.NotFound),
        };
    }
}
