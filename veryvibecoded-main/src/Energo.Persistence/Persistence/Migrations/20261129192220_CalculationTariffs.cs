using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Energo.Persistence.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CalculationTariffs : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "DirectorySequence",
                schema: "calculation",
                table: "tariff",
                type: "bigint",
                nullable: false,
                defaultValueSql: "nextval('access.directory_sequence')");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "RecordedAt",
                schema: "calculation",
                table: "tariff",
                type: "timestamp with time zone",
                nullable: false,
                defaultValueSql: "CURRENT_TIMESTAMP");

            migrationBuilder.CreateIndex(
                name: "IX_tariff_DirectorySequence",
                schema: "calculation",
                table: "tariff",
                column: "DirectorySequence");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_tariff_DirectorySequence",
                schema: "calculation",
                table: "tariff");

            migrationBuilder.DropColumn(
                name: "DirectorySequence",
                schema: "calculation",
                table: "tariff");

            migrationBuilder.DropColumn(
                name: "RecordedAt",
                schema: "calculation",
                table: "tariff");
        }
    }
}
