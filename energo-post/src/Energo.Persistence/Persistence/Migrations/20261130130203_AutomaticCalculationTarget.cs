using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Energo.Persistence.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AutomaticCalculationTarget : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "TargetPointId",
                schema: "calculation",
                table: "calculation_run",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_calculation_run_TargetPointId",
                schema: "calculation",
                table: "calculation_run",
                column: "TargetPointId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_calculation_run_TargetPointId",
                schema: "calculation",
                table: "calculation_run");

            migrationBuilder.DropColumn(
                name: "TargetPointId",
                schema: "calculation",
                table: "calculation_run");
        }
    }
}
