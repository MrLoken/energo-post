using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Energo.Persistence.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CalculationAllocations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "DirectorySequence",
                schema: "calculation",
                table: "allocation_rule",
                type: "bigint",
                nullable: false,
                defaultValueSql: "nextval('access.directory_sequence')");

            migrationBuilder.AddColumn<string>(
                name: "Reason",
                schema: "calculation",
                table: "allocation_rule",
                type: "character varying(500)",
                maxLength: 500,
                nullable: false,
                defaultValue: "Migrated allocation");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "RecordedAt",
                schema: "calculation",
                table: "allocation_rule",
                type: "timestamp with time zone",
                nullable: false,
                defaultValueSql: "CURRENT_TIMESTAMP");

            migrationBuilder.AddColumn<Guid>(
                name: "SupersedesId",
                schema: "calculation",
                table: "allocation_rule",
                type: "uuid",
                nullable: true);

            migrationBuilder.Sql("""
                ALTER TABLE calculation.allocation_rule
                    ALTER COLUMN "Reason" DROP DEFAULT,
                    DROP CONSTRAINT ex_allocation_rule_point_period,
                    ADD CONSTRAINT ex_allocation_rule_point_period
                        EXCLUDE USING gist ("PointId" WITH =, tstzrange("EffectiveFrom", "EffectiveTo", '[)') WITH &&)
                        WHERE ("Published" AND NOT "Archived") DEFERRABLE INITIALLY IMMEDIATE;
                """);

            migrationBuilder.CreateIndex(
                name: "IX_allocation_rule_DirectorySequence",
                schema: "calculation",
                table: "allocation_rule",
                column: "DirectorySequence");

            migrationBuilder.CreateIndex(
                name: "IX_allocation_rule_SupersedesId",
                schema: "calculation",
                table: "allocation_rule",
                column: "SupersedesId");

            migrationBuilder.AddForeignKey(
                name: "FK_allocation_rule_allocation_rule_SupersedesId",
                schema: "calculation",
                table: "allocation_rule",
                column: "SupersedesId",
                principalSchema: "calculation",
                principalTable: "allocation_rule",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                ALTER TABLE calculation.allocation_rule
                    DROP CONSTRAINT ex_allocation_rule_point_period,
                    ADD CONSTRAINT ex_allocation_rule_point_period
                        EXCLUDE USING gist ("PointId" WITH =, tstzrange("EffectiveFrom", "EffectiveTo", '[)') WITH &&)
                        WHERE ("Published" AND NOT "Archived");
                """);

            migrationBuilder.DropForeignKey(
                name: "FK_allocation_rule_allocation_rule_SupersedesId",
                schema: "calculation",
                table: "allocation_rule");

            migrationBuilder.DropIndex(
                name: "IX_allocation_rule_DirectorySequence",
                schema: "calculation",
                table: "allocation_rule");

            migrationBuilder.DropIndex(
                name: "IX_allocation_rule_SupersedesId",
                schema: "calculation",
                table: "allocation_rule");

            migrationBuilder.DropColumn(
                name: "DirectorySequence",
                schema: "calculation",
                table: "allocation_rule");

            migrationBuilder.DropColumn(
                name: "Reason",
                schema: "calculation",
                table: "allocation_rule");

            migrationBuilder.DropColumn(
                name: "RecordedAt",
                schema: "calculation",
                table: "allocation_rule");

            migrationBuilder.DropColumn(
                name: "SupersedesId",
                schema: "calculation",
                table: "allocation_rule");
        }
    }
}
