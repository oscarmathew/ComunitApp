using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ComunitApp.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AccentInsensitivePersonSearch : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                SELECT pg_advisory_xact_lock(81423602);
                CREATE EXTENSION IF NOT EXISTS unaccent WITH SCHEMA public;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Shared, data-free extension: retain it when a schema rolls back.
            // Other schemas/app instances may still use public.unaccent.
        }
    }
}
