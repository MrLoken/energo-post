using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Energo.Persistence.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ConsumptionPublicationCursor : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "PublicationSequence",
                schema: "calculation",
                table: "calculation_run",
                type: "bigint",
                nullable: true);

            migrationBuilder.Sql("""
                DO $$
                DECLARE run_id uuid;
                BEGIN
                    FOR run_id IN
                        SELECT "Id" FROM calculation.calculation_run
                        WHERE "InputVersion" IS NOT NULL AND "CompletedAt" IS NOT NULL
                        ORDER BY "CompletedAt", "DirectorySequence"
                    LOOP
                        UPDATE calculation.calculation_run
                        SET "PublicationSequence" = nextval('access.directory_sequence')
                        WHERE "Id" = run_id;
                    END LOOP;
                END;
                $$;
                """);

            migrationBuilder.CreateIndex(
                name: "IX_calculation_run_PublicationSequence",
                schema: "calculation",
                table: "calculation_run",
                column: "PublicationSequence",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_calculation_run_PublicationSequence",
                schema: "calculation",
                table: "calculation_run");

            migrationBuilder.DropColumn(
                name: "PublicationSequence",
                schema: "calculation",
                table: "calculation_run");
        }
    }
}
