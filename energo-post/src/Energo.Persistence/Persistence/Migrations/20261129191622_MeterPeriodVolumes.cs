using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Energo.Persistence.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class MeterPeriodVolumes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "AcceptedFrom",
                schema: "metering",
                table: "period_observation",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "AcceptedTo",
                schema: "metering",
                table: "period_observation",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "AcceptedZone",
                schema: "metering",
                table: "period_observation",
                type: "text",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "period_volume_revision",
                schema: "metering",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ObservationId = table.Column<Guid>(type: "uuid", nullable: false),
                    Number = table.Column<int>(type: "integer", nullable: false),
                    DirectorySequence = table.Column<long>(type: "bigint", nullable: false, defaultValueSql: "nextval('access.directory_sequence')")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_period_volume_revision", x => x.Id);
                    table.CheckConstraint("ck_period_volume_revision_number", "\"Number\" > 0");
                    table.ForeignKey(
                        name: "FK_period_volume_revision_period_observation_ObservationId",
                        column: x => x.ObservationId,
                        principalSchema: "metering",
                        principalTable: "period_observation",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.Sql("""
                WITH revisions AS (
                    SELECT p."Id", item.position,
                        jsonb_set(item.value, '{Id}', to_jsonb(coalesce(
                            (item.value->>'Id')::uuid, CASE WHEN item.position = 1 THEN p."Id" ELSE gen_random_uuid() END))) AS value
                    FROM metering.period_observation p
                    CROSS JOIN LATERAL jsonb_array_elements(p."Revisions") WITH ORDINALITY AS item(value, position)
                    WHERE p."Kind" = 0
                )
                UPDATE metering.period_observation p SET "Revisions" = grouped.revisions
                FROM (SELECT "Id", jsonb_agg(value ORDER BY position) revisions FROM revisions GROUP BY "Id") grouped
                WHERE grouped."Id" = p."Id";

                UPDATE metering.period_observation p
                SET "AcceptedFrom" = (accepted.item->'Period'->>'From')::timestamptz,
                    "AcceptedTo" = (accepted.item->'Period'->>'To')::timestamptz,
                    "AcceptedZone" = coalesce(accepted.item->>'Zone', 'total')
                FROM (
                    SELECT q."Id", item FROM metering.period_observation q
                    CROSS JOIN LATERAL jsonb_array_elements(q."Revisions") item
                    WHERE q."Kind" = 0 AND (item->>'State')::int IN (0, 1)
                ) accepted WHERE accepted."Id" = p."Id";

                INSERT INTO metering.period_volume_revision ("Id", "ObservationId", "Number")
                SELECT (revision->>'Id')::uuid, p."Id", (revision->>'Number')::int
                FROM metering.period_observation p CROSS JOIN LATERAL jsonb_array_elements(p."Revisions") revision
                WHERE p."Kind" = 0;

                ALTER TABLE metering.period_observation ADD CONSTRAINT ex_period_volume_accepted_range
                    EXCLUDE USING gist ("OwnerId" WITH =, "AcceptedZone" WITH =,
                        tstzrange("AcceptedFrom", "AcceptedTo", '[)') WITH &&)
                    WHERE ("Kind" = 0 AND NOT "Archived" AND "AcceptedFrom" IS NOT NULL AND "AcceptedTo" IS NOT NULL);
                """);

            migrationBuilder.CreateIndex(
                name: "IX_period_volume_revision_DirectorySequence",
                schema: "metering",
                table: "period_volume_revision",
                column: "DirectorySequence");

            migrationBuilder.CreateIndex(
                name: "IX_period_volume_revision_ObservationId_Number",
                schema: "metering",
                table: "period_volume_revision",
                columns: new[] { "ObservationId", "Number" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("ALTER TABLE metering.period_observation DROP CONSTRAINT ex_period_volume_accepted_range;");

            migrationBuilder.DropTable(
                name: "period_volume_revision",
                schema: "metering");

            migrationBuilder.DropColumn(
                name: "AcceptedFrom",
                schema: "metering",
                table: "period_observation");

            migrationBuilder.DropColumn(
                name: "AcceptedTo",
                schema: "metering",
                table: "period_observation");

            migrationBuilder.DropColumn(
                name: "AcceptedZone",
                schema: "metering",
                table: "period_observation");
        }
    }
}
