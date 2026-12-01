using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Energo.Persistence.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ResourceDirectoryPagination : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "DirectorySequence",
                schema: "customization",
                table: "resource_definition",
                type: "bigint",
                nullable: false,
                defaultValueSql: "nextval('access.directory_sequence')");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "RecordedAt",
                schema: "customization",
                table: "resource_definition",
                type: "timestamp with time zone",
                nullable: false,
                defaultValueSql: "CURRENT_TIMESTAMP");

            migrationBuilder.CreateIndex(
                name: "IX_resource_definition_DirectorySequence",
                schema: "customization",
                table: "resource_definition",
                column: "DirectorySequence");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_resource_definition_DirectorySequence",
                schema: "customization",
                table: "resource_definition");

            migrationBuilder.DropColumn(
                name: "DirectorySequence",
                schema: "customization",
                table: "resource_definition");

            migrationBuilder.DropColumn(
                name: "RecordedAt",
                schema: "customization",
                table: "resource_definition");
        }
    }
}
