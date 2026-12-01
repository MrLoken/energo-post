using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Energo.Persistence.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SpaceHistorySegments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "space_history",
                schema: "registry",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    SpaceId = table.Column<Guid>(type: "uuid", nullable: false),
                    EffectiveFrom = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    EffectiveTo = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Area = table.Column<decimal>(type: "numeric(27,12)", precision: 27, scale: 12, nullable: false),
                    Reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    DirectorySequence = table.Column<long>(type: "bigint", nullable: false, defaultValueSql: "nextval('access.directory_sequence')"),
                    Version = table.Column<long>(type: "bigint", nullable: false),
                    Archived = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_space_history", x => x.Id);
                    table.CheckConstraint("ck_space_history_area", "\"Area\" > 0");
                    table.CheckConstraint("ck_space_history_period", "\"EffectiveTo\" IS NULL OR \"EffectiveFrom\" < \"EffectiveTo\"");
                    table.CheckConstraint("ck_space_history_version", "\"Version\" > 0");
                    table.ForeignKey(
                        name: "FK_space_history_space_SpaceId",
                        column: x => x.SpaceId,
                        principalSchema: "registry",
                        principalTable: "space",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_space_history_SpaceId_DirectorySequence",
                schema: "registry",
                table: "space_history",
                columns: new[] { "SpaceId", "DirectorySequence" });
            migrationBuilder.Sql("""
                INSERT INTO registry.space_history
                    ("Id", "SpaceId", "EffectiveFrom", "EffectiveTo", "Area", "Reason",
                     "CreatedAt", "UpdatedAt", "Version", "Archived")
                SELECT gen_random_uuid(), s."Id", (entry->'Period'->>'From')::timestamptz,
                    (entry->'Period'->>'To')::timestamptz, (entry->>'Value')::numeric,
                    'Initial space area', s."RecordedAt", s."RecordedAt", 1, false
                FROM registry.space s CROSS JOIN LATERAL jsonb_array_elements(s."Area"->'Entries') entry;

                INSERT INTO registry.space_history
                    ("Id", "SpaceId", "EffectiveFrom", "EffectiveTo", "Area", "Reason",
                     "CreatedAt", "UpdatedAt", "Version", "Archived")
                SELECT gen_random_uuid(), s."Id", (entry->'Period'->>'From')::timestamptz,
                    (entry->'Period'->>'To')::timestamptz, (entry->>'Value')::numeric,
                    left(revision->>'Reason', 500), s."RecordedAt", s."RecordedAt", 1, true
                FROM registry.space s
                CROSS JOIN LATERAL jsonb_array_elements(s."Area"->'History') revision
                CROSS JOIN LATERAL jsonb_array_elements(revision->'Entries') entry;

                ALTER TABLE registry.space_history ADD CONSTRAINT ex_space_history_active_period
                    EXCLUDE USING gist ("SpaceId" WITH =,
                        tstzrange("EffectiveFrom", "EffectiveTo", '[)') WITH &&)
                    WHERE (NOT "Archived");
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "space_history",
                schema: "registry");
        }
    }
}
