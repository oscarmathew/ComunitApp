using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace ComunitApp.Infrastructure.Migrations;

[DbContext(typeof(CommunityDbContext))]
[Migration("20261211140000_PropertyInstallments")]
public sealed class PropertyInstallmentsMigration : Migration
{
    protected override void Up(MigrationBuilder migration) => migration.Sql("""
        CREATE TABLE assessment_plans (
            community uuid NOT NULL, agreement uuid NOT NULL, actor uuid NOT NULL REFERENCES "AspNetUsers"("Id"),
            recorded_at timestamptz NOT NULL DEFAULT current_timestamp,
            PRIMARY KEY(community,agreement), FOREIGN KEY(community,agreement) REFERENCES assessment_agreements(community,id)
        );
        CREATE TABLE assessment_property_installments (
            community uuid NOT NULL, agreement uuid NOT NULL, number integer NOT NULL CHECK(number>0),
            property uuid NOT NULL, property_name varchar(100) NOT NULL, due_date date NOT NULL,
            amount numeric(14,2) NOT NULL CHECK(amount>=0),
            PRIMARY KEY(community,agreement,number,property),
            FOREIGN KEY(community,agreement) REFERENCES assessment_plans(community,agreement),
            FOREIGN KEY(community,property) REFERENCES "Properties"("CommunityId","Id")
        );
        CREATE TRIGGER protect_plans BEFORE UPDATE OR DELETE ON assessment_plans
            FOR EACH ROW EXECUTE FUNCTION comunitapp_preserve_assessment_agreement();
        CREATE TRIGGER protect_installments BEFORE UPDATE OR DELETE ON assessment_property_installments
            FOR EACH ROW EXECUTE FUNCTION comunitapp_preserve_assessment_agreement();
        CREATE FUNCTION comunitapp_guard_installment_insert() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN
            IF NOT EXISTS (SELECT 1 FROM assessment_plans WHERE community=NEW.community AND agreement=NEW.agreement
                AND xmin=pg_current_xact_id()::text::xid) THEN
                RAISE EXCEPTION 'Installment plan is immutable' USING ERRCODE='23514';
            END IF;
            RETURN NEW;
        END $$;
        CREATE TRIGGER guard_installment_insert BEFORE INSERT ON assessment_property_installments
            FOR EACH ROW EXECUTE FUNCTION comunitapp_guard_installment_insert();
        """);
    protected override void Down(MigrationBuilder migration) => migration.Sql("""
        DO $$ BEGIN IF EXISTS(SELECT 1 FROM assessment_plans) THEN RAISE EXCEPTION 'Installment plans must be preserved'; END IF; END $$;
        DROP TABLE assessment_property_installments,assessment_plans;
        DROP FUNCTION comunitapp_guard_installment_insert();
        """);
}
