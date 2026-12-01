using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Energo.Persistence.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class MeterReadings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "reading_revision",
                schema: "metering",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ReadingId = table.Column<Guid>(type: "uuid", nullable: false),
                    Number = table.Column<int>(type: "integer", nullable: false),
                    DirectorySequence = table.Column<long>(type: "bigint", nullable: false, defaultValueSql: "nextval('access.directory_sequence')")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_reading_revision", x => x.Id);
                    table.CheckConstraint("ck_reading_revision_number", "\"Number\" > 0");
                    table.ForeignKey(
                        name: "FK_reading_revision_reading_ReadingId",
                        column: x => x.ReadingId,
                        principalSchema: "metering",
                        principalTable: "reading",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.Sql("""
                WITH revisions AS (
                    SELECT r."Id", item.position,
                        jsonb_set(item.value, '{Id}', to_jsonb(coalesce(
                            (item.value->>'Id')::uuid, CASE WHEN item.position = 1 THEN r."Id" ELSE gen_random_uuid() END))) AS value
                    FROM metering.reading r
                    CROSS JOIN LATERAL jsonb_array_elements(r."Revisions") WITH ORDINALITY AS item(value, position)
                )
                UPDATE metering.reading r SET "Revisions" = grouped.revisions
                FROM (SELECT "Id", jsonb_agg(value ORDER BY position) revisions FROM revisions GROUP BY "Id") grouped
                WHERE grouped."Id" = r."Id";

                INSERT INTO metering.reading_revision ("Id", "ReadingId", "Number")
                SELECT (revision->>'Id')::uuid, r."Id", (revision->>'Number')::int
                FROM metering.reading r CROSS JOIN LATERAL jsonb_array_elements(r."Revisions") revision;
                """);

            migrationBuilder.CreateIndex(
                name: "IX_reading_revision_DirectorySequence",
                schema: "metering",
                table: "reading_revision",
                column: "DirectorySequence");

            migrationBuilder.CreateIndex(
                name: "IX_reading_revision_ReadingId_Number",
                schema: "metering",
                table: "reading_revision",
                columns: new[] { "ReadingId", "Number" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "reading_revision",
                schema: "metering");
        }
    }
}
