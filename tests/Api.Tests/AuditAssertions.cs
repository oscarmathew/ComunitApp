using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace ComunitApp.Api.Tests;

internal static class AuditAssertions
{
    internal static async Task AssertAppendOnlyAsync<T>(DbSet<T> records) where T : class
    {
        var count = await records.CountAsync();
        Assert.True(count > 0);
        var update = await Assert.ThrowsAsync<PostgresException>(() =>
            records.ExecuteUpdateAsync(set => set.SetProperty(row => EF.Property<Guid>(row, "CommunityId"), Guid.NewGuid())));
        var delete = await Assert.ThrowsAsync<PostgresException>(() => records.ExecuteDeleteAsync());
        foreach (var error in new[] { update, delete })
        {
            Assert.Equal(PostgresErrorCodes.CheckViolation, error.SqlState);
            Assert.Equal("Audit evidence is immutable", error.MessageText);
        }
        Assert.Equal(count, await records.CountAsync());
    }
}
