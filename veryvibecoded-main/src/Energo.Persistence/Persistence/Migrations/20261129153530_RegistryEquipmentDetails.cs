using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Energo.Persistence.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RegistryEquipmentDetails : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "EquipmentId",
                schema: "maintenance",
                table: "work_order",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "EquipmentId",
                schema: "maintenance",
                table: "maintenance_plan",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "DirectorySequence",
                schema: "registry",
                table: "equipment",
                type: "bigint",
                nullable: false,
                defaultValueSql: "nextval('access.directory_sequence')");

            migrationBuilder.AddColumn<string>(
                name: "Fields",
                schema: "registry",
                table: "equipment",
                type: "jsonb",
                nullable: false,
                defaultValueSql: "'{}'::jsonb");

            migrationBuilder.AddColumn<string>(
                name: "FileIds",
                schema: "registry",
                table: "equipment",
                type: "jsonb",
                nullable: false,
                defaultValueSql: "'[]'::jsonb");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "RecordedAt",
                schema: "registry",
                table: "equipment",
                type: "timestamp with time zone",
                nullable: false,
                defaultValueSql: "CURRENT_TIMESTAMP");

            migrationBuilder.AddColumn<Guid>(
                name: "SchemaId",
                schema: "registry",
                table: "equipment",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_work_order_EquipmentId",
                schema: "maintenance",
                table: "work_order",
                column: "EquipmentId");

            migrationBuilder.CreateIndex(
                name: "IX_maintenance_plan_EquipmentId",
                schema: "maintenance",
                table: "maintenance_plan",
                column: "EquipmentId");

            migrationBuilder.CreateIndex(
                name: "IX_equipment_DirectorySequence",
                schema: "registry",
                table: "equipment",
                column: "DirectorySequence");

            migrationBuilder.CreateIndex(
                name: "IX_equipment_SchemaId",
                schema: "registry",
                table: "equipment",
                column: "SchemaId");

            migrationBuilder.AddForeignKey(
                name: "FK_equipment_entity_schema_SchemaId",
                schema: "registry",
                table: "equipment",
                column: "SchemaId",
                principalSchema: "customization",
                principalTable: "entity_schema",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_maintenance_plan_equipment_EquipmentId",
                schema: "maintenance",
                table: "maintenance_plan",
                column: "EquipmentId",
                principalSchema: "registry",
                principalTable: "equipment",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_work_order_equipment_EquipmentId",
                schema: "maintenance",
                table: "work_order",
                column: "EquipmentId",
                principalSchema: "registry",
                principalTable: "equipment",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_equipment_entity_schema_SchemaId",
                schema: "registry",
                table: "equipment");

            migrationBuilder.DropForeignKey(
                name: "FK_maintenance_plan_equipment_EquipmentId",
                schema: "maintenance",
                table: "maintenance_plan");

            migrationBuilder.DropForeignKey(
                name: "FK_work_order_equipment_EquipmentId",
                schema: "maintenance",
                table: "work_order");

            migrationBuilder.DropIndex(
                name: "IX_work_order_EquipmentId",
                schema: "maintenance",
                table: "work_order");

            migrationBuilder.DropIndex(
                name: "IX_maintenance_plan_EquipmentId",
                schema: "maintenance",
                table: "maintenance_plan");

            migrationBuilder.DropIndex(
                name: "IX_equipment_DirectorySequence",
                schema: "registry",
                table: "equipment");

            migrationBuilder.DropIndex(
                name: "IX_equipment_SchemaId",
                schema: "registry",
                table: "equipment");

            migrationBuilder.DropColumn(
                name: "EquipmentId",
                schema: "maintenance",
                table: "work_order");

            migrationBuilder.DropColumn(
                name: "EquipmentId",
                schema: "maintenance",
                table: "maintenance_plan");

            migrationBuilder.DropColumn(
                name: "DirectorySequence",
                schema: "registry",
                table: "equipment");

            migrationBuilder.DropColumn(
                name: "Fields",
                schema: "registry",
                table: "equipment");

            migrationBuilder.DropColumn(
                name: "FileIds",
                schema: "registry",
                table: "equipment");

            migrationBuilder.DropColumn(
                name: "RecordedAt",
                schema: "registry",
                table: "equipment");

            migrationBuilder.DropColumn(
                name: "SchemaId",
                schema: "registry",
                table: "equipment");
        }
    }
}
