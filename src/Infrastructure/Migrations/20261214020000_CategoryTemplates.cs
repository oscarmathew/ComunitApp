using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace ComunitApp.Infrastructure.Migrations;

[DbContext(typeof(CommunityDbContext))]
[Migration("20261214020000_CategoryTemplates")]
public sealed class CategoryTemplates : Migration
{
    protected override void Up(MigrationBuilder migration) => migration.Sql("""
        CREATE TABLE "ExpenseCategoryTemplateGroups" (
            id uuid PRIMARY KEY DEFAULT gen_random_uuid(), name varchar(100) NOT NULL CHECK(btrim(name)<>''),
            normalized varchar(100) NOT NULL UNIQUE, active boolean NOT NULL DEFAULT true,
            version bigint NOT NULL DEFAULT 1, actor uuid REFERENCES "AspNetUsers"("Id")
        );
        CREATE TABLE "ExpenseCategoryTemplates" (
            id uuid PRIMARY KEY DEFAULT gen_random_uuid(), group_id uuid NOT NULL REFERENCES "ExpenseCategoryTemplateGroups"(id),
            name varchar(100) NOT NULL CHECK(btrim(name)<>''), normalized varchar(100) NOT NULL UNIQUE,
            active boolean NOT NULL DEFAULT true, version bigint NOT NULL DEFAULT 1, actor uuid REFERENCES "AspNetUsers"("Id")
        );
        ALTER TABLE "ExpenseCategories" ADD COLUMN template_id uuid REFERENCES "ExpenseCategoryTemplates"(id);
        CREATE UNIQUE INDEX category_template_origin ON "ExpenseCategories" ("CommunityId",template_id)
            WHERE template_id IS NOT NULL;

        WITH seed(group_name,items) AS (VALUES
            ('Subministraments', ARRAY['Electricitat','Gas','Aigua','Telecomunicacions']),
            ('Manteniment', ARRAY['Manteniment ascensor','Caldera','Extintors','Portes','Reparacions']),
            ('Serveis', ARRAY['Neteja','Jardineria','Consergeria']),
            ('Administració', ARRAY['Administració i gestió','Assessorament jurídic','Correus']),
            ('Despeses bancàries', ARRAY['Comissió de remesa','Comissió de devolució','Manteniment de compte','Serveis telemàtics']),
            ('Assegurances', ARRAY['Assegurança de l’edifici','Responsabilitat civil']),
            ('Obres', ARRAY['Rehabilitació','Millores','Obres extraordinàries']),
            ('Inspeccions', ARRAY['Inspecció tècnica de l’edifici','Inspecció de l’ascensor','Inspecció d’instal·lacions'])
        ), groups AS (
            INSERT INTO "ExpenseCategoryTemplateGroups"(name,normalized)
            SELECT group_name,upper(group_name) FROM seed RETURNING id,name
        )
        INSERT INTO "ExpenseCategoryTemplates"(group_id,name,normalized)
        SELECT g.id,item,upper(item) FROM groups g JOIN seed s ON s.group_name=g.name CROSS JOIN unnest(s.items) AS item;
        """);

    protected override void Down(MigrationBuilder migration) => migration.Sql("""
        DO $$ BEGIN
            IF EXISTS (SELECT 1 FROM "ExpenseCategories" WHERE template_id IS NOT NULL)
              OR EXISTS (SELECT 1 FROM "ExpenseCategoryTemplates" WHERE actor IS NOT NULL)
              OR EXISTS (SELECT 1 FROM "ExpenseCategoryTemplateGroups" WHERE actor IS NOT NULL)
            THEN RAISE EXCEPTION 'Category template history must be preserved'; END IF;
        END $$;
        ALTER TABLE "ExpenseCategories" DROP COLUMN template_id;
        DROP TABLE "ExpenseCategoryTemplates", "ExpenseCategoryTemplateGroups";
        """);
}
