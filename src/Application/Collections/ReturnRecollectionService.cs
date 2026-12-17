using ComunitApp.Application.Common;
using ComunitApp.Application.Communities;
using ComunitApp.Application.Identity;

namespace ComunitApp.Application.Collections;

public sealed record RecollectionInput(string? Note);
public sealed record ReturnRecollection(Guid ReturnId, string Note, Guid RecordedBy, DateTimeOffset RecordedAt);

public interface IReturnRecollectionRepository
{
    Task<Outcome<ReturnRecollection>> RecordAsync(Guid community, Guid actor, Guid bankReturn, string note, CancellationToken ct);
}

// Returned receipts never re-enter a batch automatically; an administrator must approve it with a note.
public sealed class ReturnRecollectionService(
    IReturnRecollectionRepository repository, ICommunityAccessPolicy access, ICurrentAccount current) : BaseLogic(current)
{
    public const int NoteMaxLength = 1000;

    public async Task<Outcome<ReturnRecollection>> RecordAsync(
        Guid community, Guid bankReturn, RecollectionInput input, CancellationToken ct)
    {
        if (CurrentUserId is not Guid actor || !await access.CanAdministerAsync(community, ct))
            return Outcome<ReturnRecollection>.Fail(Failure.NotFound);
        var note = input.Note?.Trim();
        if (string.IsNullOrEmpty(note) || note.Length > NoteMaxLength)
            return Outcome<ReturnRecollection>.Invalid("note", "sepa.recollection.note.invalid");
        return await repository.RecordAsync(community, actor, bankReturn, note, ct);
    }
}
