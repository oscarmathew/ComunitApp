using Microsoft.EntityFrameworkCore;
namespace ComunitApp.Infrastructure.Services;

internal static class CommunityCalendar
{
    internal static async Task<DateOnly?> TodayAsAdministratorAsync(CommunityDbContext db, Guid community, Guid actor, DateTimeOffset at, CancellationToken ct)
    {
        var zone = await db.Communities.Where(c => c.Id == community && db.CanAdminister(community, actor))
            .Select(c => c.TimeZoneId).SingleOrDefaultAsync(ct);
        return zone is null ? null : DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(at, TimeZoneInfo.FindSystemTimeZoneById(zone)).DateTime);
    }
}
