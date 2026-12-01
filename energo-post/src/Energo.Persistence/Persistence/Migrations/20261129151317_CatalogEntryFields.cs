using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Energo.Persistence.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CatalogEntryFields : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "DirectorySequence",
                schema: "customization",
                table: "catalog_item",
                type: "bigint",
                nullable: false,
                defaultValueSql: "nextval('access.directory_sequence')");

            migrationBuilder.AddColumn<string>(
                name: "Fields",
                schema: "customization",
                table: "catalog_item",
                type: "jsonb",
                nullable: false,
                defaultValueSql: "'{}'::jsonb");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "RecordedAt",
                schema: "customization",
                table: "catalog_item",
                type: "timestamp with time zone",
                nullable: false,
                defaultValueSql: "CURRENT_TIMESTAMP");

            migrationBuilder.AddColumn<Guid>(
                name: "SchemaId",
                schema: "customization",
                table: "catalog_item",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_catalog_item_DirectorySequence",
                schema: "customization",
                table: "catalog_item",
                column: "DirectorySequence");

            migrationBuilder.CreateIndex(
                name: "IX_catalog_item_SchemaId",
                schema: "customization",
                table: "catalog_item",
                column: "SchemaId");

            // Existing installations can have catalog entries before the catalog directory was added.
            migrationBuilder.Sql("""
                ALTER TABLE customization.catalog_item ADD CONSTRAINT "FK_catalog_item_catalog_CatalogId"
                FOREIGN KEY ("CatalogId") REFERENCES customization.catalog("Id") ON DELETE RESTRICT NOT VALID;
                """);

            migrationBuilder.AddForeignKey(
                name: "FK_catalog_item_entity_schema_SchemaId",
                schema: "customization",
                table: "catalog_item",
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
                name: "FK_catalog_item_catalog_CatalogId",
                schema: "customization",
                table: "catalog_item");

            migrationBuilder.DropForeignKey(
                name: "FK_catalog_item_entity_schema_SchemaId",
                schema: "customization",
                table: "catalog_item");

            migrationBuilder.DropIndex(
                name: "IX_catalog_item_DirectorySequence",
                schema: "customization",
                table: "catalog_item");

            migrationBuilder.DropIndex(
                name: "IX_catalog_item_SchemaId",
                schema: "customization",
                table: "catalog_item");

            migrationBuilder.DropColumn(
                name: "DirectorySequence",
                schema: "customization",
                table: "catalog_item");

            migrationBuilder.DropColumn(
                name: "Fields",
                schema: "customization",
                table: "catalog_item");

            migrationBuilder.DropColumn(
                name: "RecordedAt",
                schema: "customization",
                table: "catalog_item");

            migrationBuilder.DropColumn(
                name: "SchemaId",
                schema: "customization",
                table: "catalog_item");
        }
    }
}
