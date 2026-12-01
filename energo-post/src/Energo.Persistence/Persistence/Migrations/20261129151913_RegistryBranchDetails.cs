using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Energo.Persistence.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RegistryBranchDetails : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "DirectorySequence",
                schema: "registry",
                table: "branch",
                type: "bigint",
                nullable: false,
                defaultValueSql: "nextval('access.directory_sequence')");

            migrationBuilder.AddColumn<string>(
                name: "Fields",
                schema: "registry",
                table: "branch",
                type: "jsonb",
                nullable: false,
                defaultValueSql: "'{}'::jsonb");

            migrationBuilder.AddColumn<DateOnly>(
                name: "OperationFrom",
                schema: "registry",
                table: "branch",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "OperationTo",
                schema: "registry",
                table: "branch",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "RecordedAt",
                schema: "registry",
                table: "branch",
                type: "timestamp with time zone",
                nullable: false,
                defaultValueSql: "CURRENT_TIMESTAMP");

            migrationBuilder.AddColumn<Guid>(
                name: "SchemaId",
                schema: "registry",
                table: "branch",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_branch_DirectorySequence",
                schema: "registry",
                table: "branch",
                column: "DirectorySequence");

            migrationBuilder.CreateIndex(
                name: "IX_branch_SchemaId",
                schema: "registry",
                table: "branch",
                column: "SchemaId");

            migrationBuilder.AddForeignKey(
                name: "FK_branch_entity_schema_SchemaId",
                schema: "registry",
                table: "branch",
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
                name: "FK_branch_entity_schema_SchemaId",
                schema: "registry",
                table: "branch");

            migrationBuilder.DropIndex(
                name: "IX_branch_DirectorySequence",
                schema: "registry",
                table: "branch");

            migrationBuilder.DropIndex(
                name: "IX_branch_SchemaId",
                schema: "registry",
                table: "branch");

            migrationBuilder.DropColumn(
                name: "DirectorySequence",
                schema: "registry",
                table: "branch");

            migrationBuilder.DropColumn(
                name: "Fields",
                schema: "registry",
                table: "branch");

            migrationBuilder.DropColumn(
                name: "OperationFrom",
                schema: "registry",
                table: "branch");

            migrationBuilder.DropColumn(
                name: "OperationTo",
                schema: "registry",
                table: "branch");

            migrationBuilder.DropColumn(
                name: "RecordedAt",
                schema: "registry",
                table: "branch");

            migrationBuilder.DropColumn(
                name: "SchemaId",
                schema: "registry",
                table: "branch");
        }
    }
}
