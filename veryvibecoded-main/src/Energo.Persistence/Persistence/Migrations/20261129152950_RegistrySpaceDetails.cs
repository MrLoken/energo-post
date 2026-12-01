using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Energo.Persistence.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RegistrySpaceDetails : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "DirectorySequence",
                schema: "registry",
                table: "space",
                type: "bigint",
                nullable: false,
                defaultValueSql: "nextval('access.directory_sequence')");

            migrationBuilder.AddColumn<string>(
                name: "Fields",
                schema: "registry",
                table: "space",
                type: "jsonb",
                nullable: false,
                defaultValueSql: "'{}'::jsonb");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "RecordedAt",
                schema: "registry",
                table: "space",
                type: "timestamp with time zone",
                nullable: false,
                defaultValueSql: "CURRENT_TIMESTAMP");

            migrationBuilder.AddColumn<Guid>(
                name: "SchemaId",
                schema: "registry",
                table: "space",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_space_DirectorySequence",
                schema: "registry",
                table: "space",
                column: "DirectorySequence");

            migrationBuilder.CreateIndex(
                name: "IX_space_SchemaId",
                schema: "registry",
                table: "space",
                column: "SchemaId");

            migrationBuilder.AddForeignKey(
                name: "FK_space_entity_schema_SchemaId",
                schema: "registry",
                table: "space",
                column: "SchemaId",
                principalSchema: "customization",
                principalTable: "entity_schema",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_space_entity_schema_SchemaId",
                schema: "registry",
                table: "space");

            migrationBuilder.DropIndex(
                name: "IX_space_DirectorySequence",
                schema: "registry",
                table: "space");

            migrationBuilder.DropIndex(
                name: "IX_space_SchemaId",
                schema: "registry",
                table: "space");

            migrationBuilder.DropColumn(
                name: "DirectorySequence",
                schema: "registry",
                table: "space");

            migrationBuilder.DropColumn(
                name: "Fields",
                schema: "registry",
                table: "space");

            migrationBuilder.DropColumn(
                name: "RecordedAt",
                schema: "registry",
                table: "space");

            migrationBuilder.DropColumn(
                name: "SchemaId",
                schema: "registry",
                table: "space");
        }
    }
}
