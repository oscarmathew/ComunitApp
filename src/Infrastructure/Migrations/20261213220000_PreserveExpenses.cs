using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace ComunitApp.Infrastructure.Migrations;

[DbContext(typeof(CommunityDbContext))]
[Migration("20261213220000_PreserveExpenses")]
public sealed class PreserveExpenses : Migration
{
    protected override void Up(MigrationBuilder migration) => migration.Sql("""
        CREATE FUNCTION comunitapp_preserve_expense() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN
            RAISE EXCEPTION 'Expense history is immutable' USING ERRCODE='23514';
        END $$;
        CREATE TRIGGER preserve_expenses BEFORE UPDATE OR DELETE ON "Expenses"
            FOR EACH ROW EXECUTE FUNCTION comunitapp_preserve_expense();
        """);

    protected override void Down(MigrationBuilder migration) => migration.Sql("""
        DROP TRIGGER preserve_expenses ON "Expenses";
        DROP FUNCTION comunitapp_preserve_expense();
        """);
}
