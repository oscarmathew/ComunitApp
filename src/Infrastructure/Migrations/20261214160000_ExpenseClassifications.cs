using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace ComunitApp.Infrastructure.Migrations;

[DbContext(typeof(CommunityDbContext))]
[Migration("20261214160000_ExpenseClassifications")]
public sealed class ExpenseClassifications : Migration
{
    protected override void Up(MigrationBuilder migration) => migration.Sql("""
        CREATE TABLE expense_classifications (
            community uuid NOT NULL, expense uuid NOT NULL, revision integer NOT NULL CHECK (revision > 0),
            request_id uuid NOT NULL, actor uuid NOT NULL REFERENCES "AspNetUsers"("Id"),
            recorded_at timestamptz NOT NULL DEFAULT clock_timestamp(),
            reason varchar(1000) NOT NULL CHECK (btrim(reason) <> ''),
            previous_description varchar(1000) NOT NULL, previous_category uuid NOT NULL,
            description varchar(1000) NOT NULL CHECK (btrim(description) <> ''), category uuid NOT NULL,
            PRIMARY KEY (community, expense, revision), UNIQUE (community, request_id),
            FOREIGN KEY (community,expense) REFERENCES "Expenses"("CommunityId","Id"),
            FOREIGN KEY (community,previous_category) REFERENCES "ExpenseCategories"("CommunityId","Id"),
            FOREIGN KEY (community,category) REFERENCES "ExpenseCategories"("CommunityId","Id"),
            CHECK (description <> previous_description OR category <> previous_category)
        );
        CREATE INDEX ix_expense_classifications_history ON expense_classifications (community,recorded_at DESC);
        CREATE TRIGGER preserve_expense_classifications BEFORE UPDATE OR DELETE ON expense_classifications
            FOR EACH ROW EXECUTE FUNCTION comunitapp_preserve_expense();

        CREATE VIEW classified_expenses AS
            SELECT e."CommunityId", e."Id", COALESCE(c.category,e."CategoryId") AS "CategoryId", e."Date",
                COALESCE(c.description,e."Description")::varchar(1000) AS "Description",
                e."Amount", e."Currency", e."Origin", e."CreatedByUserId", e."CreatedAt"
            FROM "Expenses" e LEFT JOIN LATERAL (
                SELECT description,category FROM expense_classifications
                WHERE community=e."CommunityId" AND expense=e."Id" ORDER BY revision DESC LIMIT 1
            ) c ON true;
        CREATE OR REPLACE VIEW current_expenses AS
            SELECT e.* FROM classified_expenses e WHERE NOT EXISTS (
                SELECT 1 FROM expense_corrections c WHERE c.community=e."CommunityId" AND c.original=e."Id");
        """);

    protected override void Down(MigrationBuilder migration) => migration.Sql("""
        DO $$ BEGIN
            IF EXISTS (SELECT 1 FROM expense_classifications) THEN
                RAISE EXCEPTION 'Cannot remove recorded expense classifications';
            END IF;
        END $$;
        CREATE OR REPLACE VIEW current_expenses AS
            SELECT e.* FROM "Expenses" e WHERE NOT EXISTS (
                SELECT 1 FROM expense_corrections c WHERE c.community=e."CommunityId" AND c.original=e."Id");
        DROP VIEW classified_expenses;
        DROP TABLE expense_classifications;
        """);
}
