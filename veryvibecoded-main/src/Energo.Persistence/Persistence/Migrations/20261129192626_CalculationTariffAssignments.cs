using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Energo.Persistence.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CalculationTariffAssignments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<string>(
                name: "Zone",
                schema: "calculation",
                table: "tariff_assignment",
                type: "character varying(500)",
                maxLength: 500,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(50)",
                oldMaxLength: 50);

            migrationBuilder.AddColumn<bool>(
                name: "Archived",
                schema: "calculation",
                table: "tariff_assignment",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<long>(
                name: "DirectorySequence",
                schema: "calculation",
                table: "tariff_assignment",
                type: "bigint",
                nullable: false,
                defaultValueSql: "nextval('access.directory_sequence')");

            migrationBuilder.AddColumn<string>(
                name: "Reason",
                schema: "calculation",
                table: "tariff_assignment",
                type: "character varying(500)",
                maxLength: 500,
                nullable: false,
                defaultValue: "Migrated tariff assignment");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "RecordedAt",
                schema: "calculation",
                table: "tariff_assignment",
                type: "timestamp with time zone",
                nullable: false,
                defaultValueSql: "CURRENT_TIMESTAMP");

            migrationBuilder.AddColumn<Guid>(
                name: "SupersedesId",
                schema: "calculation",
                table: "tariff_assignment",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "Version",
                schema: "calculation",
                table: "tariff_assignment",
                type: "bigint",
                nullable: false,
                defaultValue: 1L);

            migrationBuilder.Sql("""
                ALTER TABLE calculation.tariff_assignment
                    ALTER COLUMN "Version" DROP DEFAULT, ALTER COLUMN "Archived" DROP DEFAULT, ALTER COLUMN "Reason" DROP DEFAULT,
                    DROP CONSTRAINT ex_tariff_assignment_point_zone_period,
                    ADD CONSTRAINT ex_tariff_assignment_point_zone_period
                        EXCLUDE USING gist ("PointId" WITH =, "Zone" WITH =,
                            tstzrange("EffectiveFrom", "EffectiveTo", '[)') WITH &&)
                        WHERE (NOT "Archived") DEFERRABLE INITIALLY IMMEDIATE;
                """);

            migrationBuilder.CreateIndex(
                name: "IX_tariff_assignment_DirectorySequence",
                schema: "calculation",
                table: "tariff_assignment",
                column: "DirectorySequence");

            migrationBuilder.CreateIndex(
                name: "IX_tariff_assignment_SupersedesId",
                schema: "calculation",
                table: "tariff_assignment",
                column: "SupersedesId");

            migrationBuilder.AddCheckConstraint(
                name: "ck_tariff_assignment_version",
                schema: "calculation",
                table: "tariff_assignment",
                sql: "\"Version\" > 0");

            migrationBuilder.AddForeignKey(
                name: "FK_tariff_assignment_tariff_assignment_SupersedesId",
                schema: "calculation",
                table: "tariff_assignment",
                column: "SupersedesId",
                principalSchema: "calculation",
                principalTable: "tariff_assignment",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                ALTER TABLE calculation.tariff_assignment DROP CONSTRAINT ex_tariff_assignment_point_zone_period;
                ALTER TABLE calculation.tariff_assignment ADD CONSTRAINT ex_tariff_assignment_point_zone_period
                    EXCLUDE USING gist ("PointId" WITH =, "Zone" WITH =, tstzrange("EffectiveFrom", "EffectiveTo", '[)') WITH &&);
                """);

            migrationBuilder.DropForeignKey(
                name: "FK_tariff_assignment_tariff_assignment_SupersedesId",
                schema: "calculation",
                table: "tariff_assignment");

            migrationBuilder.DropIndex(
                name: "IX_tariff_assignment_DirectorySequence",
                schema: "calculation",
                table: "tariff_assignment");

            migrationBuilder.DropIndex(
                name: "IX_tariff_assignment_SupersedesId",
                schema: "calculation",
                table: "tariff_assignment");

            migrationBuilder.DropCheckConstraint(
                name: "ck_tariff_assignment_version",
                schema: "calculation",
                table: "tariff_assignment");

            migrationBuilder.DropColumn(
                name: "Archived",
                schema: "calculation",
                table: "tariff_assignment");

            migrationBuilder.DropColumn(
                name: "DirectorySequence",
                schema: "calculation",
                table: "tariff_assignment");

            migrationBuilder.DropColumn(
                name: "Reason",
                schema: "calculation",
                table: "tariff_assignment");

            migrationBuilder.DropColumn(
                name: "RecordedAt",
                schema: "calculation",
                table: "tariff_assignment");

            migrationBuilder.DropColumn(
                name: "SupersedesId",
                schema: "calculation",
                table: "tariff_assignment");

            migrationBuilder.DropColumn(
                name: "Version",
                schema: "calculation",
                table: "tariff_assignment");

            migrationBuilder.AlterColumn<string>(
                name: "Zone",
                schema: "calculation",
                table: "tariff_assignment",
                type: "character varying(50)",
                maxLength: 50,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(500)",
                oldMaxLength: 500);
        }
    }
}
