using ComunitApp.Application.Finance;
using ComunitApp.Domain.Banking;
using ComunitApp.Infrastructure;
using ComunitApp.Infrastructure.Finance;
using Xunit;

namespace ComunitApp.Api.Tests;

internal static class CollectionFixtures
{
    internal static async Task<StatementCredit> ImportAsync(CommunityDbContext db, BankAccount bank, string amount, string description = "Transferència")
    {
        var batch = new StatementBatch(bank.CommunityId, bank.Id, Guid.NewGuid(), Guid.NewGuid().ToString("N") +
            Guid.NewGuid().ToString("N"), new string('a', 64), bank.CreatedByUserId, DateTimeOffset.UtcNow);
        var row = new StatementImportRow(bank.CommunityId, batch.Id, Guid.NewGuid(), 2, new(2027, 3, 5), null,
            description, amount, null, []);
        var result = await new StatementRepository(db).StoreAsync(batch, [row], default);
        Assert.Equal(FinancialWriteStatus.Written, result.Status);
        return new(bank.CommunityId, batch.Id, row.Id);
    }
}
