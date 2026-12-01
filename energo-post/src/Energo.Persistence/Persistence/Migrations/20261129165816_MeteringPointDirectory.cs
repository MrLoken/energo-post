using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Energo.Persistence.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class MeteringPointDirectory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "DirectorySequence",
                schema: "metering",
                table: "metering_point",
                type: "bigint",
                nullable: false,
                defaultValueSql: "nextval('access.directory_sequence')");

            migrationBuilder.AddColumn<string>(
                name: "Fields",
                schema: "metering",
                table: "metering_point",
                type: "jsonb",
                nullable: false,
                defaultValue: "{}");

            migrationBuilder.AddColumn<string>(
                name: "Name",
                schema: "metering",
                table: "metering_point",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "RecordedAt",
                schema: "metering",
                table: "metering_point",
                type: "timestamp with time zone",
                nullable: false,
                defaultValueSql: "CURRENT_TIMESTAMP");

            migrationBuilder.AddColumn<Guid>(
                name: "UnitId",
                schema: "metering",
                table: "metering_point",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "source_rule",
                schema: "metering",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PointId = table.Column<Guid>(type: "uuid", nullable: false),
                    DirectorySequence = table.Column<long>(type: "bigint", nullable: false, defaultValueSql: "nextval('access.directory_sequence')"),
                    EffectiveFrom = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    EffectiveTo = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Source = table.Column<int>(type: "integer", nullable: false),
                    Reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false),
                    Archived = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_source_rule", x => x.Id);
                    table.CheckConstraint("ck_source_rule_period", "\"EffectiveTo\" IS NULL OR \"EffectiveFrom\" < \"EffectiveTo\"");
                    table.CheckConstraint("ck_source_rule_source", "\"Source\" IN (0, 1)");
                    table.CheckConstraint("ck_source_rule_version", "\"Version\" > 0");
                    table.ForeignKey(
                        name: "FK_source_rule_metering_point_PointId",
                        column: x => x.PointId,
                        principalSchema: "metering",
                        principalTable: "metering_point",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.Sql("""
                ALTER TABLE metering.metering_point ALTER COLUMN "Fields" DROP DEFAULT;

                INSERT INTO metering.source_rule
                    ("Id", "PointId", "EffectiveFrom", "EffectiveTo", "Source", "Reason", "CreatedAt", "UpdatedAt", "Version", "Archived")
                SELECT gen_random_uuid(), p."Id", (entry->'Period'->>'From')::timestamptz,
                       (entry->'Period'->>'To')::timestamptz, (entry->>'Value')::integer,
                       left(snapshot.reason, 500), coalesce(audit.created, p."RecordedAt"),
                       coalesce(audit.updated, p."RecordedAt"), CASE WHEN snapshot.archived THEN 2 ELSE 1 END, snapshot.archived
                FROM metering.metering_point p
                LEFT JOIN LATERAL (
                    SELECT min(e."OccurredAt") AS created, max(e."OccurredAt") AS updated
                    FROM exchange.audit_entry e WHERE e."EntityType" = 'MeteringPoint' AND e."EntityId" = p."Id"
                ) audit ON true
                CROSS JOIN LATERAL (
                    SELECT p."Source"->'Entries' AS entries, 'Migrated primary source' AS reason, false AS archived
                    UNION ALL
                    SELECT revision->'Entries', revision->>'Reason', true
                    FROM jsonb_array_elements(p."Source"->'History') revision
                ) snapshot
                CROSS JOIN LATERAL jsonb_array_elements(snapshot.entries) entry;

                ALTER TABLE metering.source_rule ADD CONSTRAINT ex_source_rule_active_period
                EXCLUDE USING gist ("PointId" WITH =, tstzrange("EffectiveFrom", "EffectiveTo", '[)') WITH &&)
                WHERE (NOT "Archived");
                """);

            migrationBuilder.CreateIndex(
                name: "IX_metering_point_DirectorySequence",
                schema: "metering",
                table: "metering_point",
                column: "DirectorySequence");

            migrationBuilder.CreateIndex(
                name: "IX_metering_point_UnitId",
                schema: "metering",
                table: "metering_point",
                column: "UnitId");

            migrationBuilder.CreateIndex(
                name: "IX_source_rule_PointId_DirectorySequence",
                schema: "metering",
                table: "source_rule",
                columns: new[] { "PointId", "DirectorySequence" });

            migrationBuilder.AddForeignKey(
                name: "FK_metering_point_unit_UnitId",
                schema: "metering",
                table: "metering_point",
                column: "UnitId",
                principalSchema: "customization",
                principalTable: "unit",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_metering_point_unit_UnitId",
                schema: "metering",
                table: "metering_point");

            migrationBuilder.DropTable(
                name: "source_rule",
                schema: "metering");

            migrationBuilder.DropIndex(
                name: "IX_metering_point_DirectorySequence",
                schema: "metering",
                table: "metering_point");

            migrationBuilder.DropIndex(
                name: "IX_metering_point_UnitId",
                schema: "metering",
                table: "metering_point");

            migrationBuilder.DropColumn(
                name: "DirectorySequence",
                schema: "metering",
                table: "metering_point");

            migrationBuilder.DropColumn(
                name: "Fields",
                schema: "metering",
                table: "metering_point");

            migrationBuilder.DropColumn(
                name: "Name",
                schema: "metering",
                table: "metering_point");

            migrationBuilder.DropColumn(
                name: "RecordedAt",
                schema: "metering",
                table: "metering_point");

            migrationBuilder.DropColumn(
                name: "UnitId",
                schema: "metering",
                table: "metering_point");
        }
    }
}
