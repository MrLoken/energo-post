using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Energo.Persistence.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class BranchHistorySegments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "branch_history",
                schema: "registry",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    BranchId = table.Column<Guid>(type: "uuid", nullable: false),
                    RegionId = table.Column<Guid>(type: "uuid", nullable: false),
                    EffectiveFrom = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    EffectiveTo = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Parameters = table.Column<string>(type: "jsonb", nullable: false),
                    Reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    DirectorySequence = table.Column<long>(type: "bigint", nullable: false, defaultValueSql: "nextval('access.directory_sequence')"),
                    Version = table.Column<long>(type: "bigint", nullable: false),
                    Archived = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_branch_history", x => x.Id);
                    table.CheckConstraint("ck_branch_history_period", "\"EffectiveTo\" IS NULL OR \"EffectiveFrom\" < \"EffectiveTo\"");
                    table.CheckConstraint("ck_branch_history_version", "\"Version\" > 0");
                    table.ForeignKey(
                        name: "FK_branch_history_branch_BranchId",
                        column: x => x.BranchId,
                        principalSchema: "registry",
                        principalTable: "branch",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_branch_history_BranchId_DirectorySequence",
                schema: "registry",
                table: "branch_history",
                columns: new[] { "BranchId", "DirectorySequence" });
            migrationBuilder.Sql("""
                INSERT INTO registry.branch_history
                    ("Id", "BranchId", "RegionId", "EffectiveFrom", "EffectiveTo", "Parameters",
                     "Reason", "CreatedAt", "UpdatedAt", "Version", "Archived")
                SELECT gen_random_uuid(), b."Id", (entry->'Value'->>'RegionId')::uuid,
                    (entry->'Period'->>'From')::timestamptz, (entry->'Period'->>'To')::timestamptz,
                    entry->'Value', 'Initial branch parameters', b."RecordedAt", b."RecordedAt", 1, false
                FROM registry.branch b
                CROSS JOIN LATERAL jsonb_array_elements(b."Parameters"->'Entries') entry;

                INSERT INTO registry.branch_history
                    ("Id", "BranchId", "RegionId", "EffectiveFrom", "EffectiveTo", "Parameters",
                     "Reason", "CreatedAt", "UpdatedAt", "Version", "Archived")
                SELECT gen_random_uuid(), b."Id", (entry->'Value'->>'RegionId')::uuid,
                    (entry->'Period'->>'From')::timestamptz, (entry->'Period'->>'To')::timestamptz,
                    entry->'Value', left(revision->>'Reason', 500), b."RecordedAt", b."RecordedAt", 1, true
                FROM registry.branch b
                CROSS JOIN LATERAL jsonb_array_elements(b."Parameters"->'History') revision
                CROSS JOIN LATERAL jsonb_array_elements(revision->'Entries') entry;

                ALTER TABLE registry.branch_history ADD CONSTRAINT ex_branch_history_active_period
                    EXCLUDE USING gist ("BranchId" WITH =,
                        tstzrange("EffectiveFrom", "EffectiveTo", '[)') WITH &&)
                    WHERE (NOT "Archived");
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "branch_history",
                schema: "registry");
        }
    }
}
