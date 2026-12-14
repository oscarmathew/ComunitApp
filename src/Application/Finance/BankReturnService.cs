using ComunitApp.Application.Common;
using ComunitApp.Application.Identity;

namespace ComunitApp.Application.Finance;

public sealed record DebitKey(Guid Community, Guid Batch, Guid Row);
public sealed record ReturnInput(Guid RequestId, Guid Allocation, string Reason, Guid? Fee, bool AcknowledgeDuplicate);
public sealed record ReturnOption(Guid Allocation, string PropertyName, string PayerName, DateOnly DueDate,
    string? Reference, DateOnly PaidOn, string Description);
public sealed record FeeOption(Guid Id, string Description, DateOnly Date, string Amount);
public sealed record ReturnEntry(Guid Id, string PropertyName, string PayerName, DateOnly DueDate, string? Reference,
    DateOnly PaidOn, string Reason, string? FeeDescription, string? FeeAmount, string? Cancellation);
public sealed record ReturnReview(IReadOnlyList<ReturnOption> Options, IReadOnlyList<FeeOption> Fees,
    IReadOnlyList<ReturnEntry> History, bool Duplicate, bool MoreOptions, bool MoreFees);
public sealed record OutstandingReceipt(Guid Id, Guid Property, string Kind, string PropertyName, string PayerName,
    DateOnly DueDate, string? Reference, string Amount, string Remaining, bool Returned, bool Overdue);

public sealed record OutstandingReport(IReadOnlyList<OutstandingReceipt> Items, int Page, int PageSize,
    bool HasNext, long Count, string Total, DateOnly AsOf);

public interface IOutstandingCsvWriter
{
    byte[] Write(OutstandingReport report);
}

public interface IBankReturnRepository
{
    Task<Outcome<ReturnReview>> ReviewAsync(DebitKey key, Guid actor, PageQuery page, CancellationToken ct);
    Task<Outcome<Guid>> RegisterAsync(DebitKey key, Guid actor, ReturnInput input, CancellationToken ct);
    Task<Outcome<Guid>> CancelAsync(DebitKey key, Guid actor, Guid id, string reason, CancellationToken ct);
    Task<Outcome<OutstandingReport>> OutstandingAsync(Guid community, Guid actor, PageQuery page, CancellationToken ct);
}

public sealed class BankReturnService(ICurrentAccount current, IBankReturnRepository repository, IOutstandingCsvWriter writer) : BaseLogic(current)
{
    public Task<Outcome<ReturnReview>> ReviewAsync(DebitKey key, PageQuery page, CancellationToken ct)
    {
        if (CurrentUserId is not Guid actor) return Task.FromResult(Outcome<ReturnReview>.Fail(Failure.Unauthorized));
        var error = Validation.Check<ReturnReview, PageQuery>(new PageQueryValidator(), page);
        return error is null ? repository.ReviewAsync(key, actor, page, ct) : Task.FromResult(error);
    }

    public Task<Outcome<Guid>> RegisterAsync(DebitKey key, ReturnInput input, CancellationToken ct)
    {
        if (CurrentUserId is not Guid actor) return Task.FromResult(Outcome<Guid>.Fail(Failure.Unauthorized));
        if (input.RequestId == Guid.Empty || input.Allocation == Guid.Empty || input.Fee == Guid.Empty ||
            string.IsNullOrWhiteSpace(input.Reason) || input.Reason.Length > 1000)
            return Task.FromResult(Outcome<Guid>.Invalid("return", "bankReturn.invalid"));
        return repository.RegisterAsync(key, actor, input with { Reason = input.Reason.Trim() }, ct);
    }

    public Task<Outcome<Guid>> CancelAsync(DebitKey key, Guid id, ReversalInput input, CancellationToken ct)
    {
        if (CurrentUserId is not Guid actor) return Task.FromResult(Outcome<Guid>.Fail(Failure.Unauthorized));
        if (string.IsNullOrWhiteSpace(input.Reason) || input.Reason.Length > 1000)
            return Task.FromResult(Outcome<Guid>.Invalid("reason", "bankReturn.reason.invalid"));
        return repository.CancelAsync(key, actor, id, input.Reason.Trim(), ct);
    }

    public Task<Outcome<OutstandingReport>> OutstandingAsync(Guid community, PageQuery page, CancellationToken ct)
    {
        if (CurrentUserId is not Guid actor) return Task.FromResult(Outcome<OutstandingReport>.Fail(Failure.Unauthorized));
        var error = Validation.Check<OutstandingReport, PageQuery>(new PageQueryValidator(), page);
        return error is null ? repository.OutstandingAsync(community, actor, page, ct) : Task.FromResult(error);
    }

    public const int MaximumExportRows = 5000;

    public async Task<Outcome<byte[]>> ExportOutstandingAsync(Guid community, string? search, CancellationToken ct)
    {
        if (CurrentUserId is not Guid actor) return Outcome<byte[]>.Fail(Failure.Unauthorized);
        var page = new PageQuery(Search: search);
        var error = Validation.Check<byte[], PageQuery>(new PageQueryValidator(), page);
        if (error is not null) return error;
        var result = await repository.OutstandingAsync(community, actor, page with { PageSize = MaximumExportRows }, ct);
        if (result.Error is { } failure) return Outcome<byte[]>.Fail(failure);
        var report = result.Value!;
        if (report.Count > MaximumExportRows || report.Count != report.Items.Count)
            return Outcome<byte[]>.Invalid("search", "report.export.tooMany");
        return Outcome<byte[]>.Success(writer.Write(report));
    }
}
