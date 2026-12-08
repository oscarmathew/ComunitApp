using ComunitApp.Application.Common;
using ComunitApp.Application.Communities;
using ComunitApp.Application.Identity;
using ComunitApp.Domain.Governance;
using FluentValidation;
namespace ComunitApp.Application.Governance;

public sealed record BoardSeatDetails(Guid RoleId, string Name, bool IsPresident, Guid? PersonId, string? PersonName);
public sealed record BoardDetails(Guid Id, long Version, bool Confirmed, DateOnly EffectiveOn, DateTimeOffset At, string Reason, Guid ActorUserId, IReadOnlyList<BoardSeatDetails> Seats);
public sealed record BoardState(long Version, DateOnly Today, BoardDetails? Current, BoardDetails? Draft);
public sealed record BoardHistory(Guid Id, long Version, bool Confirmed, DateOnly EffectiveOn, DateTimeOffset At, string Reason);
public sealed record BoardSeatInput(Guid RoleId, string Name, Guid? PersonId);
public sealed record BoardInput(long Version, bool Confirm, DateOnly EffectiveOn, string Reason, IReadOnlyList<BoardSeatInput> Seats);
public interface IBoardRepository
{
    Task<BoardState?> GetAsync(Guid community, Guid actor, DateTimeOffset at, CancellationToken ct);
    Task<BoardDetails?> RevisionAsync(Guid community, Guid revision, Guid actor, CancellationToken ct);
    Task<IReadOnlyList<BoardHistory>> HistoryAsync(Guid community, Guid actor, PageQuery page, CancellationToken ct);
    Task<WriteStatus> AppendAsync(BoardRevision revision, long expectedVersion, CancellationToken ct);
}
public sealed class BoardInputValidator : AbstractValidator<BoardInput>
{
    public BoardInputValidator()
    {
        RuleFor(x => x.Version).InclusiveBetween(0, long.MaxValue - 1).WithErrorCode("version.invalid");
        RuleFor(x => x.Reason).Must(BoardRevision.ValidReason).WithErrorCode("board.reason.invalid");
        RuleFor(x => x.EffectiveOn).NotEqual(default(DateOnly)).WithErrorCode("board.date.invalid");
        RuleFor(x => x.Seats).Must((input, seats) => seats is not null && seats.Count is >= 1 and <= 100 &&
            seats.All(x => x is not null && x.RoleId != Guid.Empty && x.PersonId != Guid.Empty && BoardSeat.ValidName(x.Name)) &&
            seats.Select(x => x.RoleId).Distinct().Count() == seats.Count &&
            seats.Select(x => x.RoleId == BoardSeat.PresidentRoleId ? "PRESIDENT" : x.Name.Trim().ToUpperInvariant()).Distinct().Count() == seats.Count &&
            seats.Count(x => x.RoleId == BoardSeat.PresidentRoleId) == 1 &&
            (!input.Confirm || seats.Single(x => x.RoleId == BoardSeat.PresidentRoleId).PersonId.HasValue)).WithErrorCode("board.seats.invalid");
    }
}
public sealed class BoardService(IBoardRepository boards, ICommunityAccessPolicy access, ICurrentAccount current, TimeProvider time) : BaseLogic(current)
{
    private Task<bool> Allowed(Guid community, CancellationToken ct) => CurrentUserId.HasValue ? access.CanAdministerAsync(community, ct) : Task.FromResult(false);
    public async Task<Outcome<BoardState>> GetAsync(Guid community, CancellationToken ct)
    {
        if (!await Allowed(community, ct)) return Outcome<BoardState>.Fail(Failure.NotFound);
        var state = await boards.GetAsync(community, CurrentUserId!.Value, time.GetUtcNow(), ct);
        return state is null ? Outcome<BoardState>.Fail(Failure.NotFound) : Outcome<BoardState>.Success(state);
    }
    public async Task<Outcome<BoardDetails>> RevisionAsync(Guid community, Guid revision, CancellationToken ct)
    {
        if (!await Allowed(community, ct)) return Outcome<BoardDetails>.Fail(Failure.NotFound);
        var result = await boards.RevisionAsync(community, revision, CurrentUserId!.Value, ct);
        return result is null ? Outcome<BoardDetails>.Fail(Failure.NotFound) : Outcome<BoardDetails>.Success(result);
    }
    public async Task<Outcome<PageWindow<BoardHistory>>> HistoryAsync(Guid community, PageQuery page, CancellationToken ct)
    {
        if (!await Allowed(community, ct)) return Outcome<PageWindow<BoardHistory>>.Fail(Failure.NotFound);
        var invalid = Validation.Check<PageWindow<BoardHistory>, PageQuery>(new PageQueryValidator(), page);
        return invalid ?? Outcome<PageWindow<BoardHistory>>.Success(PageWindow<BoardHistory>.From(await boards.HistoryAsync(community, CurrentUserId!.Value, page with { IncludeNext = true }, ct), page.Page, page.PageSize));
    }
    public async Task<Outcome<bool>> SaveAsync(Guid community, BoardInput input, CancellationToken ct)
    {
        if (!await Allowed(community, ct)) return Outcome<bool>.Fail(Failure.NotFound);
        var invalid = Validation.Check<bool, BoardInput>(new BoardInputValidator(), input);
        if (invalid is not null) return invalid;
        var at = time.GetUtcNow(); var state = await boards.GetAsync(community, CurrentUserId!.Value, at, ct);
        if (state is null) return Outcome<bool>.Fail(Failure.NotFound);
        if (state.Version != input.Version) return Outcome<bool>.Fail(Failure.Conflict);
        if (input.Confirm && (input.EffectiveOn > state.Today || (state.Current is not null && input.EffectiveOn < state.Current.EffectiveOn)))
            return Outcome<bool>.Invalid("effectiveOn", "board.date.invalid");
        var id = Guid.NewGuid();
        var seats = input.Seats.Select(x => new BoardSeat(community, id, x.RoleId, x.Name, x.PersonId)).ToArray();
        var revision = new BoardRevision(community, id, input.Version + 1, input.Confirm, input.EffectiveOn, CurrentUserId.Value, at, input.Reason, seats);
        return await boards.AppendAsync(revision, input.Version, ct) switch
        {
            WriteStatus.Updated => Outcome<bool>.Success(true),
            WriteStatus.Conflict => Outcome<bool>.Fail(Failure.Conflict),
            _ => Outcome<bool>.Fail(Failure.NotFound),
        };
    }
}
