using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Energo.Persistence.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AnalyticsAnomalyEvidence : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<Guid>(
                name: "SnapshotId",
                schema: "analytics",
                table: "anomaly",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AddColumn<long>(
                name: "DirectorySequence",
                schema: "analytics",
                table: "anomaly",
                type: "bigint",
                nullable: false,
                defaultValueSql: "nextval('access.directory_sequence')");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "From",
                schema: "analytics",
                table: "anomaly",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "InputVersion",
                schema: "analytics",
                table: "anomaly",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Metric",
                schema: "analytics",
                table: "anomaly",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ResourceId",
                schema: "analytics",
                table: "anomaly",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "RuleId",
                schema: "analytics",
                table: "anomaly",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "RunId",
                schema: "analytics",
                table: "anomaly",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Severity",
                schema: "analytics",
                table: "anomaly",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "To",
                schema: "analytics",
                table: "anomaly",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_anomaly_DirectorySequence",
                schema: "analytics",
                table: "anomaly",
                column: "DirectorySequence");

            migrationBuilder.CreateIndex(
                name: "IX_anomaly_ResourceId",
                schema: "analytics",
                table: "anomaly",
                column: "ResourceId");

            migrationBuilder.CreateIndex(
                name: "IX_anomaly_RuleId_BranchId_ResourceId_From_To_InputVersion",
                schema: "analytics",
                table: "anomaly",
                columns: new[] { "RuleId", "BranchId", "ResourceId", "From", "To", "InputVersion" },
                unique: true,
                filter: "\"RuleId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_anomaly_RunId",
                schema: "analytics",
                table: "anomaly",
                column: "RunId");

            migrationBuilder.AddCheckConstraint(
                name: "ck_anomaly_evidence",
                schema: "analytics",
                table: "anomaly",
                sql: "(\"SnapshotId\" IS NOT NULL AND \"RunId\" IS NULL AND \"RuleId\" IS NULL AND \"ResourceId\" IS NULL\n    AND \"From\" IS NULL AND \"To\" IS NULL AND \"InputVersion\" IS NULL AND \"Severity\" IS NULL AND \"Metric\" IS NULL)\nOR (\"SnapshotId\" IS NULL AND \"RunId\" IS NOT NULL AND \"RuleId\" IS NOT NULL AND \"ResourceId\" IS NOT NULL\n    AND \"From\" IS NOT NULL AND \"To\" IS NOT NULL AND \"To\" > \"From\"\n    AND \"InputVersion\" IS NOT NULL AND \"Severity\" IS NOT NULL AND \"Metric\" IS NOT NULL)");

            migrationBuilder.AddForeignKey(
                name: "FK_anomaly_anomaly_rule_RuleId",
                schema: "analytics",
                table: "anomaly",
                column: "RuleId",
                principalSchema: "analytics",
                principalTable: "anomaly_rule",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_anomaly_calculation_run_RunId",
                schema: "analytics",
                table: "anomaly",
                column: "RunId",
                principalSchema: "calculation",
                principalTable: "calculation_run",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_anomaly_resource_definition_ResourceId",
                schema: "analytics",
                table: "anomaly",
                column: "ResourceId",
                principalSchema: "customization",
                principalTable: "resource_definition",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_anomaly_anomaly_rule_RuleId",
                schema: "analytics",
                table: "anomaly");

            migrationBuilder.DropForeignKey(
                name: "FK_anomaly_calculation_run_RunId",
                schema: "analytics",
                table: "anomaly");

            migrationBuilder.DropForeignKey(
                name: "FK_anomaly_resource_definition_ResourceId",
                schema: "analytics",
                table: "anomaly");

            migrationBuilder.DropIndex(
                name: "IX_anomaly_DirectorySequence",
                schema: "analytics",
                table: "anomaly");

            migrationBuilder.DropIndex(
                name: "IX_anomaly_ResourceId",
                schema: "analytics",
                table: "anomaly");

            migrationBuilder.DropIndex(
                name: "IX_anomaly_RuleId_BranchId_ResourceId_From_To_InputVersion",
                schema: "analytics",
                table: "anomaly");

            migrationBuilder.DropIndex(
                name: "IX_anomaly_RunId",
                schema: "analytics",
                table: "anomaly");

            migrationBuilder.DropCheckConstraint(
                name: "ck_anomaly_evidence",
                schema: "analytics",
                table: "anomaly");

            migrationBuilder.DropColumn(
                name: "DirectorySequence",
                schema: "analytics",
                table: "anomaly");

            migrationBuilder.DropColumn(
                name: "From",
                schema: "analytics",
                table: "anomaly");

            migrationBuilder.DropColumn(
                name: "InputVersion",
                schema: "analytics",
                table: "anomaly");

            migrationBuilder.DropColumn(
                name: "Metric",
                schema: "analytics",
                table: "anomaly");

            migrationBuilder.DropColumn(
                name: "ResourceId",
                schema: "analytics",
                table: "anomaly");

            migrationBuilder.DropColumn(
                name: "RuleId",
                schema: "analytics",
                table: "anomaly");

            migrationBuilder.DropColumn(
                name: "RunId",
                schema: "analytics",
                table: "anomaly");

            migrationBuilder.DropColumn(
                name: "Severity",
                schema: "analytics",
                table: "anomaly");

            migrationBuilder.DropColumn(
                name: "To",
                schema: "analytics",
                table: "anomaly");

            migrationBuilder.AlterColumn<Guid>(
                name: "SnapshotId",
                schema: "analytics",
                table: "anomaly",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);
        }
    }
}
