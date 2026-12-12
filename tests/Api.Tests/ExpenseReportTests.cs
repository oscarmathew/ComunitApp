using System.Text;
using ComunitApp.Application.Finance;
using ComunitApp.Domain.Communities;
using ComunitApp.Domain.Expenses;
using ComunitApp.Infrastructure.Finance;
using ComunitApp.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace ComunitApp.Api.Tests;

public sealed class ExpenseReportTests
{
    [PostgresFact]
    public async Task ReportsKeepExactGlobalTotalsAcrossPagesPeriodsSearchAndTenantBoundaries()
    {
        await using var fixture = await ContractDatabase.CreateAsync(); await using var db = fixture.Context();
        var community = Guid.NewGuid(); var other = Guid.NewGuid(); var user = Guid.NewGuid(); var member = Guid.NewGuid(); var category = Guid.NewGuid(); var secondCategory = Guid.NewGuid(); var foreign = Guid.NewGuid(); var now = DateTimeOffset.UtcNow;
        db.Users.AddRange(new ApplicationUser { Id = user }, new ApplicationUser { Id = member });
        db.Communities.AddRange(new Community(community, "A", "UTC"), new Community(other, "B", "UTC"));
        db.CommunityMemberships.AddRange(MembershipFixtures.Create(db, community, user, true), MembershipFixtures.Create(db, other, user, true), MembershipFixtures.Create(db, community, member));
        db.ExpenseCategories.AddRange(new ExpenseCategory(community, category, "Aigua", null), new ExpenseCategory(community, secondCategory, "Neteja", null), new ExpenseCategory(other, foreign, "B", null));
        db.Expenses.AddRange(new Expense(community, Guid.NewGuid(), category, new(2026, 12, 1), "Servei primer", "12.30", user, now, "Manual"),
            new Expense(community, Guid.NewGuid(), secondCategory, new(2026, 12, 31), "Servei últim", "0.01", user, now, "Manual"),
            new Expense(community, Guid.NewGuid(), category, new(2027, 1, 1), "Altre període", "10.00", user, now, "Manual"),
            new Expense(other, Guid.NewGuid(), foreign, new(2026, 12, 1), "Foreign", "9999.99", user, now, "Manual"));
        db.Expenses.AddRange(Enumerable.Range(0, 1000).Select(_ => new Expense(community, Guid.NewGuid(), category, new(2026, 1, 1), "Big", "99999999999999999999999999.99", user, now, "Manual")));
        await db.SaveChangesAsync(); var reader = new ExpenseReportReader(db);
        var query = new ExpenseReportQuery(new(2026, 12, 1), new(2026, 12, 31), PageSize: 1, Descending: false);
        var report = (await reader.ReadAsync(community, user, query, default))!;
        Assert.Equal(2, report.Count); Assert.Equal("12.31", report.Total); Assert.True(report.Rows.HasNext); Assert.Equal("Servei primer", Assert.Single(report.Rows.Items).Description);
        Assert.Equal("A", report.CommunityName);
        var breakdown = new[] { new ExpenseCategoryTotal(category, "Aigua", 1, "12.30"),
            new ExpenseCategoryTotal(secondCategory, "Neteja", 1, "0.01") };
        Assert.Equal(breakdown, report.Categories);
        report = (await reader.ReadAsync(community, user, query with { Page = 2 }, default))!;
        Assert.Equal(breakdown, report.Categories);
        Assert.Equal("12.31", report.Total); Assert.False(report.Rows.HasNext); Assert.Equal("Servei últim", Assert.Single(report.Rows.Items).Description);
        report = (await reader.ReadAsync(community, user, query with { Search = "últim" }, default))!; Assert.Equal("0.01", report.Total); Assert.Equal(1, report.Count);
        Assert.Equal(breakdown[1], Assert.Single(report.Categories));
        report = (await reader.ReadAsync(community, user, query with { Search = "absent" }, default))!;
        Assert.Empty(report.Categories); Assert.Equal("0.00", report.Total); Assert.Equal(0, report.Count);
        report = (await reader.ReadAsync(community, user, new(Search: "Big", PageSize: 1), default))!;
        Assert.Equal(1000, report.Count); Assert.Equal("99999999999999999999999999990.00", report.Total);
        Assert.Equal(report.Total, Assert.Single(report.Categories).Total);
        var exported = (await reader.ReadExportAsync(community, user, query, 5000, default))!; Assert.Equal(2, exported.Count);
        Assert.Equal("Servei primer", exported[0].Description); Assert.DoesNotContain(exported, row => row.Description == "Foreign");
        Assert.Equal(11, (await reader.ReadExportAsync(community, user, new(Search: "Big"), 10, default))!.Count);
        Assert.Null(await reader.ReadAsync(community, member, query, default)); Assert.Null(await reader.ReadExportAsync(community, member, query, 5000, default));
        Assert.Null(await reader.ReadAsync(Guid.NewGuid(), user, query, default));
        await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE \"CommunityMemberships\" SET \"IsAdministrator\"=false WHERE \"CommunityId\"={community} AND \"UserId\"={user}");
        Assert.Null(await reader.ReadAsync(community, user, query, default));
    }
    [Theory]
    [InlineData("=HYPERLINK(\"https://example.test\")")]
    [InlineData("  +1+1")]
    [InlineData("\t-1+1")]
    [InlineData("\uFEFF @SUM(1)")]
    public void CsvQuotesMultilineTextPreservesCentsAndNeutralizesSpreadsheetFormulas(string description)
    {
        var row = new ExpenseDetails(Guid.NewGuid(), Guid.NewGuid(), "Aigua; \"comuna\"\nQuota", new(2026, 12, 8), description, "12.30", "EUR", "Manual", new(2026, 12, 8, 12, 0, 0, TimeSpan.Zero));
        var bytes = new ExpenseCsvWriter().Write([row]); Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, bytes[..3]);
        var text = Encoding.UTF8.GetString(bytes); Assert.Contains("\"'" + description.Replace("\"", "\"\"") + "\"", text);
        Assert.Contains("\"Aigua; \"\"comuna\"\"\nQuota\"", text); Assert.Contains("\"12,30\";\"EUR\"", text); Assert.Contains("\"2026-12-08\"", text);
        Assert.EndsWith("\r\n", text);
    }
}
