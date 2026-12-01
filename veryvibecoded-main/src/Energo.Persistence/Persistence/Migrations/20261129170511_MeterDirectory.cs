using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Energo.Persistence.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class MeterDirectory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "DirectorySequence",
                schema: "metering",
                table: "meter",
                type: "bigint",
                nullable: false,
                defaultValueSql: "nextval('access.directory_sequence')");

            migrationBuilder.AddColumn<string>(
                name: "FileIds",
                schema: "metering",
                table: "meter",
                type: "jsonb",
                nullable: false,
                defaultValue: "[]");

            migrationBuilder.AddColumn<DateOnly>(
                name: "InitialVerificationDueOn",
                schema: "metering",
                table: "meter",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Manufacturer",
                schema: "metering",
                table: "meter",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Model",
                schema: "metering",
                table: "meter",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "RecordedAt",
                schema: "metering",
                table: "meter",
                type: "timestamp with time zone",
                nullable: false,
                defaultValueSql: "CURRENT_TIMESTAMP");

            migrationBuilder.CreateTable(
                name: "meter_verification",
                schema: "metering",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    MeterId = table.Column<Guid>(type: "uuid", nullable: false),
                    DirectorySequence = table.Column<long>(type: "bigint", nullable: false, defaultValueSql: "nextval('access.directory_sequence')"),
                    VerifiedOn = table.Column<DateOnly>(type: "date", nullable: false),
                    ValidUntil = table.Column<DateOnly>(type: "date", nullable: false),
                    Result = table.Column<int>(type: "integer", nullable: false),
                    CertificateFileId = table.Column<Guid>(type: "uuid", nullable: false),
                    Reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false),
                    Archived = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_meter_verification", x => x.Id);
                    table.CheckConstraint("ck_meter_verification_dates", "\"VerifiedOn\" <= \"ValidUntil\"");
                    table.CheckConstraint("ck_meter_verification_result", "\"Result\" IN (0, 1)");
                    table.CheckConstraint("ck_meter_verification_version", "\"Version\" > 0");
                    table.ForeignKey(
                        name: "FK_meter_verification_meter_MeterId",
                        column: x => x.MeterId,
                        principalSchema: "metering",
                        principalTable: "meter",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.Sql("""
                ALTER TABLE metering.meter ALTER COLUMN "FileIds" DROP DEFAULT;

                INSERT INTO metering.meter_verification
                    ("Id", "MeterId", "VerifiedOn", "ValidUntil", "Result", "CertificateFileId", "Reason", "CreatedAt", "UpdatedAt", "Version", "Archived")
                SELECT gen_random_uuid(), m."Id", (entry->>'PerformedOn')::date, (entry->>'ValidUntil')::date,
                       coalesce((entry->>'Result')::integer, 0), (entry->>'DocumentId')::uuid, 'Migrated verification',
                       coalesce(audit.created, m."RecordedAt"), coalesce(audit.created, m."RecordedAt"), 1, false
                FROM metering.meter m
                CROSS JOIN LATERAL jsonb_array_elements(m."Verifications") WITH ORDINALITY AS item(entry, position)
                LEFT JOIN LATERAL (
                    SELECT e."OccurredAt" AS created
                    FROM exchange.audit_entry e WHERE e."EntityType" = 'Meter' AND e."EntityId" = m."Id"
                      AND e."Action" = 'meterVerified'
                    ORDER BY e."Version"
                    OFFSET item.position - 1 LIMIT 1
                ) audit ON true;
                """);

            migrationBuilder.CreateIndex(
                name: "IX_meter_DirectorySequence",
                schema: "metering",
                table: "meter",
                column: "DirectorySequence");

            migrationBuilder.CreateIndex(
                name: "IX_meter_verification_MeterId_DirectorySequence",
                schema: "metering",
                table: "meter_verification",
                columns: new[] { "MeterId", "DirectorySequence" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "meter_verification",
                schema: "metering");

            migrationBuilder.DropIndex(
                name: "IX_meter_DirectorySequence",
                schema: "metering",
                table: "meter");

            migrationBuilder.DropColumn(
                name: "DirectorySequence",
                schema: "metering",
                table: "meter");

            migrationBuilder.DropColumn(
                name: "FileIds",
                schema: "metering",
                table: "meter");

            migrationBuilder.DropColumn(
                name: "InitialVerificationDueOn",
                schema: "metering",
                table: "meter");

            migrationBuilder.DropColumn(
                name: "Manufacturer",
                schema: "metering",
                table: "meter");

            migrationBuilder.DropColumn(
                name: "Model",
                schema: "metering",
                table: "meter");

            migrationBuilder.DropColumn(
                name: "RecordedAt",
                schema: "metering",
                table: "meter");
        }
    }
}
