using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ComunitApp.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class GlobalAdministratorsAdministerAllCommunities : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                CREATE FUNCTION comunitapp_can_administer(community uuid, actor uuid) RETURNS boolean
                LANGUAGE sql STABLE AS $$
                    SELECT EXISTS (SELECT 1 FROM "Communities" c WHERE c."Id" = community) AND (
                        EXISTS (SELECT 1 FROM "CommunityMemberships" m
                            WHERE m."CommunityId" = community AND m."UserId" = actor AND m."IsEnabled" AND m."IsAdministrator")
                        OR EXISTS (SELECT 1 FROM "AspNetUserRoles" ur JOIN "AspNetRoles" r ON r."Id" = ur."RoleId"
                            WHERE ur."UserId" = actor AND r."NormalizedName" = 'GLOBALADMINISTRATOR'))
                $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP FUNCTION comunitapp_can_administer(uuid, uuid);");
        }
    }
}
