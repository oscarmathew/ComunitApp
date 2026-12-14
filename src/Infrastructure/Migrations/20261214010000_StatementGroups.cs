using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace ComunitApp.Infrastructure.Migrations;

[DbContext(typeof(CommunityDbContext))]
[Migration("20261214010000_StatementGroups")]
public sealed class StatementGroups : Migration
{
    protected override void Up(MigrationBuilder migration) => migration.Sql("""
        CREATE TABLE statement_review_hints (
            community uuid NOT NULL, source_row uuid NOT NULL, label varchar(160) NOT NULL,
            guidance varchar(500) NOT NULL, individual boolean NOT NULL,
            PRIMARY KEY (community,source_row),
            FOREIGN KEY (community,source_row) REFERENCES "StatementRows"("CommunityId","Id")
        );
        CREATE TABLE statement_group_reviews (
            community uuid NOT NULL, request_id uuid NOT NULL, account uuid NOT NULL,
            actor uuid NOT NULL REFERENCES "AspNetUsers"("Id"), category uuid NOT NULL,
            rows uuid[] NOT NULL, request_hash bytea NOT NULL, recorded_at timestamptz NOT NULL DEFAULT clock_timestamp(),
            PRIMARY KEY (community,request_id),
            FOREIGN KEY (community,account) REFERENCES "BankAccounts"("CommunityId","Id"),
            FOREIGN KEY (community,category) REFERENCES "ExpenseCategories"("CommunityId","Id")
        );
        CREATE TRIGGER protect_statement_group_reviews BEFORE UPDATE OR DELETE ON statement_group_reviews
            FOR EACH ROW EXECUTE FUNCTION comunitapp_preserve_statement_category_rules();
        """);

    protected override void Down(MigrationBuilder migration) => migration.Sql("""
        DO $$ BEGIN
            IF EXISTS (SELECT 1 FROM statement_group_reviews) OR EXISTS (SELECT 1 FROM statement_review_hints)
            THEN RAISE EXCEPTION 'Cannot remove statement review history'; END IF;
        END $$;
        DROP TABLE statement_group_reviews, statement_review_hints;
        """);
}
