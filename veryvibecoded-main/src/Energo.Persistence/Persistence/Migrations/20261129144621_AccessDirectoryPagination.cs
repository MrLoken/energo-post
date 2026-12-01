using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Energo.Persistence.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AccessDirectoryPagination : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateSequence(
                name: "directory_sequence",
                schema: "access");

            migrationBuilder.AddColumn<long>(
                name: "DirectorySequence",
                schema: "access",
                table: "role_assignment",
                type: "bigint",
                nullable: false,
                defaultValueSql: "nextval('access.directory_sequence')");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "CreatedAt",
                schema: "access",
                table: "AspNetUsers",
                type: "timestamp with time zone",
                nullable: false,
                defaultValueSql: "CURRENT_TIMESTAMP");

            migrationBuilder.AddColumn<long>(
                name: "DirectorySequence",
                schema: "access",
                table: "AspNetUsers",
                type: "bigint",
                nullable: false,
                defaultValueSql: "nextval('access.directory_sequence')");

            migrationBuilder.Sql("""
                UPDATE access."AspNetUsers" u
                SET "CreatedAt" = COALESCE(
                    (SELECT min(a."OccurredAt") FROM exchange.audit_entry a
                     WHERE a."EntityType" = 'User' AND a."EntityId" = u."Id" AND a."Version" = 1),
                    (SELECT min(a."OccurredAt") FROM exchange.audit_entry a
                     JOIN access.role_assignment r ON r."Id" = a."EntityId"
                     WHERE a."EntityType" = 'RoleAssignment' AND a."Version" = 1
                       AND a."ActorId" = u."Id" AND r."UserId" = u."Id"),
                    u."CreatedAt");
                """);

            migrationBuilder.CreateIndex(
                name: "IX_role_assignment_DirectorySequence",
                schema: "access",
                table: "role_assignment",
                column: "DirectorySequence");

            migrationBuilder.CreateIndex(
                name: "IX_AspNetUsers_DirectorySequence",
                schema: "access",
                table: "AspNetUsers",
                column: "DirectorySequence");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_role_assignment_DirectorySequence",
                schema: "access",
                table: "role_assignment");

            migrationBuilder.DropIndex(
                name: "IX_AspNetUsers_DirectorySequence",
                schema: "access",
                table: "AspNetUsers");

            migrationBuilder.DropColumn(
                name: "DirectorySequence",
                schema: "access",
                table: "role_assignment");

            migrationBuilder.DropColumn(
                name: "CreatedAt",
                schema: "access",
                table: "AspNetUsers");

            migrationBuilder.DropColumn(
                name: "DirectorySequence",
                schema: "access",
                table: "AspNetUsers");

            migrationBuilder.DropSequence(
                name: "directory_sequence",
                schema: "access");
        }
    }
}
