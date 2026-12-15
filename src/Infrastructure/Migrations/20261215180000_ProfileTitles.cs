using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace ComunitApp.Infrastructure.Migrations;

[DbContext(typeof(CommunityDbContext))]
[Migration("20261215180000_ProfileTitles")]
public sealed class ProfileTitles : Migration
{
    protected override void Up(MigrationBuilder migration) => migration.Sql("""
        ALTER TABLE "StatementImportProfiles" DROP CONSTRAINT "CK_StatementImportProfiles_Format",
            ADD CONSTRAINT "CK_StatementImportProfiles_Format" CHECK ("FormatVersion" IN (1, 2) AND "Currency" = 'EUR');
        """);

    protected override void Down(MigrationBuilder migration) => migration.Sql("""
        ALTER TABLE "StatementImportProfiles" DROP CONSTRAINT "CK_StatementImportProfiles_Format",
            ADD CONSTRAINT "CK_StatementImportProfiles_Format" CHECK ("FormatVersion" = 1 AND "Currency" = 'EUR');
        """);
}
