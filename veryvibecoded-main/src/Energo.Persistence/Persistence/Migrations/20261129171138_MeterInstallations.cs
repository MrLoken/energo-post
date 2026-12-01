using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Energo.Persistence.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class MeterInstallations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "DirectorySequence",
                schema: "metering",
                table: "installation",
                type: "bigint",
                nullable: false,
                defaultValueSql: "nextval('access.directory_sequence')");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "RecordedAt",
                schema: "metering",
                table: "installation",
                type: "timestamp with time zone",
                nullable: false,
                defaultValueSql: "CURRENT_TIMESTAMP");

            migrationBuilder.AddColumn<string>(
                name: "Registers",
                schema: "metering",
                table: "installation",
                type: "jsonb",
                nullable: false,
                defaultValue: "[]");

            migrationBuilder.Sql("""
                ALTER TABLE metering.installation ALTER COLUMN "Registers" DROP DEFAULT;
                UPDATE metering.installation i
                SET "Registers" = coalesce((
                    SELECT jsonb_agg(jsonb_build_object(
                        'Id', v.key, 'Zone', coalesce(definition->>'Zone', v.key),
                        'Name', coalesce(definition->>'Name', definition->>'Zone', v.key),
                        'UnitId', coalesce(definition->>'UnitId', r."BaseUnit"->>'Id'),
                        'Modulus', definition->'Modulus') ORDER BY v.key)
                    FROM jsonb_each(i."InitialValues") v
                    LEFT JOIN LATERAL (
                        SELECT x AS definition FROM jsonb_array_elements(m."Registers") x WHERE x->>'Id' = v.key
                        LIMIT 1
                    ) original ON true
                ), '[]'::jsonb)
                FROM metering.meter m JOIN customization.resource_definition r ON r."Id" = m."ResourceId"
                WHERE m."Id" = i."MeterId";
                """);

            ConfigureExclusions(migrationBuilder, deferrable: true);

            migrationBuilder.CreateIndex(
                name: "IX_installation_DirectorySequence",
                schema: "metering",
                table: "installation",
                column: "DirectorySequence");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            ConfigureExclusions(migrationBuilder, deferrable: false);

            migrationBuilder.DropIndex(
                name: "IX_installation_DirectorySequence",
                schema: "metering",
                table: "installation");

            migrationBuilder.DropColumn(
                name: "DirectorySequence",
                schema: "metering",
                table: "installation");

            migrationBuilder.DropColumn(
                name: "RecordedAt",
                schema: "metering",
                table: "installation");

            migrationBuilder.DropColumn(
                name: "Registers",
                schema: "metering",
                table: "installation");
        }

        private static void ConfigureExclusions(MigrationBuilder migrationBuilder, bool deferrable)
        {
            var mode = deferrable ? "DEFERRABLE INITIALLY IMMEDIATE" : "NOT DEFERRABLE";
            migrationBuilder.Sql($"""
                ALTER TABLE metering.installation
                    DROP CONSTRAINT ex_installation_meter_period,
                    DROP CONSTRAINT ex_installation_point_period,
                    ADD CONSTRAINT ex_installation_meter_period
                        EXCLUDE USING gist ("MeterId" WITH =, tstzrange("EffectiveFrom", "EffectiveTo", '[)') WITH &&) {mode},
                    ADD CONSTRAINT ex_installation_point_period
                        EXCLUDE USING gist ("PointId" WITH =, tstzrange("EffectiveFrom", "EffectiveTo", '[)') WITH &&) {mode};
                """);
        }
    }
}
