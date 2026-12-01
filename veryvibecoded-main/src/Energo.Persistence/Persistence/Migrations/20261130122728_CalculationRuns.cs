using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Energo.Persistence.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CalculationRuns : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "calculation_run",
                schema: "calculation",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    BranchIds = table.Column<Guid[]>(type: "uuid[]", nullable: false),
                    IntegrationTokenId = table.Column<Guid>(type: "uuid", nullable: true),
                    From = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    To = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CompletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    DirectorySequence = table.Column<long>(type: "bigint", nullable: false, defaultValueSql: "nextval('access.directory_sequence')"),
                    InputVersion = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    Inputs = table.Column<string>(type: "jsonb", nullable: false),
                    Coverage = table.Column<string>(type: "jsonb", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_calculation_run", x => x.Id);
                    table.CheckConstraint("ck_calculation_run_period", "\"From\" < \"To\"");
                    table.ForeignKey(
                        name: "FK_calculation_run_background_job_Id",
                        column: x => x.Id,
                        principalSchema: "exchange",
                        principalTable: "background_job",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "consumption_line",
                schema: "calculation",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RunId = table.Column<Guid>(type: "uuid", nullable: false),
                    PointId = table.Column<Guid>(type: "uuid", nullable: false),
                    BranchId = table.Column<Guid>(type: "uuid", nullable: false),
                    RegionId = table.Column<Guid>(type: "uuid", nullable: false),
                    ResourceId = table.Column<Guid>(type: "uuid", nullable: false),
                    UnitId = table.Column<Guid>(type: "uuid", nullable: false),
                    Zone = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    From = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    To = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Volume = table.Column<decimal>(type: "numeric(27,12)", precision: 27, scale: 12, nullable: false),
                    Net = table.Column<decimal>(type: "numeric(17,2)", precision: 17, scale: 2, nullable: true),
                    Vat = table.Column<decimal>(type: "numeric(17,2)", precision: 17, scale: 2, nullable: true),
                    TariffId = table.Column<Guid>(type: "uuid", nullable: true),
                    AllocationRuleId = table.Column<Guid>(type: "uuid", nullable: true),
                    ObservationIds = table.Column<Guid[]>(type: "uuid[]", nullable: false),
                    EstimatedShare = table.Column<decimal>(type: "numeric(13,12)", precision: 13, scale: 12, nullable: false),
                    IncludedInTotals = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_consumption_line", x => x.Id);
                    table.CheckConstraint("ck_consumption_line_cost", "(\"Net\" IS NULL) = (\"Vat\" IS NULL)");
                    table.CheckConstraint("ck_consumption_line_estimated_share", "\"EstimatedShare\" BETWEEN 0 AND 1");
                    table.CheckConstraint("ck_consumption_line_period", "\"From\" < \"To\"");
                    table.CheckConstraint("ck_consumption_line_volume", "\"Volume\" >= 0");
                    table.ForeignKey(
                        name: "FK_consumption_line_calculation_run_RunId",
                        column: x => x.RunId,
                        principalSchema: "calculation",
                        principalTable: "calculation_run",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_calculation_run_DirectorySequence",
                schema: "calculation",
                table: "calculation_run",
                column: "DirectorySequence");

            migrationBuilder.CreateIndex(
                name: "IX_calculation_run_InputVersion",
                schema: "calculation",
                table: "calculation_run",
                column: "InputVersion");

            migrationBuilder.CreateIndex(
                name: "IX_consumption_line_BranchId_From",
                schema: "calculation",
                table: "consumption_line",
                columns: new[] { "BranchId", "From" });

            migrationBuilder.CreateIndex(
                name: "IX_consumption_line_PointId_From",
                schema: "calculation",
                table: "consumption_line",
                columns: new[] { "PointId", "From" });

            migrationBuilder.CreateIndex(
                name: "IX_consumption_line_RunId",
                schema: "calculation",
                table: "consumption_line",
                column: "RunId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "consumption_line",
                schema: "calculation");

            migrationBuilder.DropTable(
                name: "calculation_run",
                schema: "calculation");
        }
    }
}
