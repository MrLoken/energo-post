using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Energo.Persistence.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AnalyticsAnomalyRules : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "anomaly_rule",
                schema: "analytics",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    DirectorySequence = table.Column<long>(type: "bigint", nullable: false, defaultValueSql: "nextval('access.directory_sequence')"),
                    Name = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    Kind = table.Column<int>(type: "integer", nullable: false),
                    ResourceId = table.Column<Guid>(type: "uuid", nullable: true),
                    Scope = table.Column<string>(type: "jsonb", nullable: false),
                    Threshold = table.Column<decimal>(type: "numeric(27,12)", precision: 27, scale: 12, nullable: false),
                    MinimumHistoryPeriods = table.Column<int>(type: "integer", nullable: false),
                    Enabled = table.Column<bool>(type: "boolean", nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false),
                    Archived = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_anomaly_rule", x => x.Id);
                    table.CheckConstraint("ck_anomaly_rule_version", "\"Version\" > 0");
                    table.ForeignKey(
                        name: "FK_anomaly_rule_resource_definition_ResourceId",
                        column: x => x.ResourceId,
                        principalSchema: "customization",
                        principalTable: "resource_definition",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_anomaly_rule_DirectorySequence",
                schema: "analytics",
                table: "anomaly_rule",
                column: "DirectorySequence");

            migrationBuilder.CreateIndex(
                name: "IX_anomaly_rule_ResourceId",
                schema: "analytics",
                table: "anomaly_rule",
                column: "ResourceId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "anomaly_rule",
                schema: "analytics");
        }
    }
}
