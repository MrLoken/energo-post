using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Energo.Persistence.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class WorkOrderDetails : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<Guid>(
                name: "AssigneeId",
                schema: "maintenance",
                table: "work_order",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AddColumn<string>(
                name: "Description",
                schema: "maintenance",
                table: "work_order",
                type: "character varying(10000)",
                maxLength: 10000,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<long>(
                name: "DirectorySequence",
                schema: "maintenance",
                table: "work_order",
                type: "bigint",
                nullable: false,
                defaultValueSql: "nextval('access.directory_sequence')");

            migrationBuilder.AddColumn<string>(
                name: "Fields",
                schema: "maintenance",
                table: "work_order",
                type: "jsonb",
                nullable: false,
                defaultValueSql: "'{}'::jsonb");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "RecordedAt",
                schema: "maintenance",
                table: "work_order",
                type: "timestamp with time zone",
                nullable: false,
                defaultValueSql: "CURRENT_TIMESTAMP");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ScheduledAt",
                schema: "maintenance",
                table: "work_order",
                type: "timestamp with time zone",
                nullable: false,
                defaultValue: new DateTimeOffset(new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)));

            migrationBuilder.AddColumn<Guid>(
                name: "SchemaId",
                schema: "maintenance",
                table: "work_order",
                type: "uuid",
                nullable: true);

            migrationBuilder.Sql("""
                UPDATE maintenance.work_order SET "Description" = "Title", "ScheduledAt" = "DueAt"
                """);

            migrationBuilder.CreateIndex(
                name: "IX_work_order_BranchId_State_DueAt",
                schema: "maintenance",
                table: "work_order",
                columns: new[] { "BranchId", "State", "DueAt" });

            migrationBuilder.CreateIndex(
                name: "IX_work_order_DirectorySequence",
                schema: "maintenance",
                table: "work_order",
                column: "DirectorySequence");

            migrationBuilder.CreateIndex(
                name: "IX_work_order_SchemaId",
                schema: "maintenance",
                table: "work_order",
                column: "SchemaId");

            migrationBuilder.AddCheckConstraint(
                name: "ck_work_order_schedule",
                schema: "maintenance",
                table: "work_order",
                sql: "\"ScheduledAt\" <= \"DueAt\"");

            migrationBuilder.AddForeignKey(
                name: "FK_work_order_entity_schema_SchemaId",
                schema: "maintenance",
                table: "work_order",
                column: "SchemaId",
                principalSchema: "customization",
                principalTable: "entity_schema",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $$ BEGIN
                  IF EXISTS (SELECT 1 FROM maintenance.work_order WHERE "AssigneeId" IS NULL) THEN
                    RAISE EXCEPTION 'Assign all work orders before downgrading WorkOrderDetails';
                  END IF;
                END $$;
                """);
            migrationBuilder.DropForeignKey(
                name: "FK_work_order_entity_schema_SchemaId",
                schema: "maintenance",
                table: "work_order");

            migrationBuilder.DropIndex(
                name: "IX_work_order_BranchId_State_DueAt",
                schema: "maintenance",
                table: "work_order");

            migrationBuilder.DropIndex(
                name: "IX_work_order_DirectorySequence",
                schema: "maintenance",
                table: "work_order");

            migrationBuilder.DropIndex(
                name: "IX_work_order_SchemaId",
                schema: "maintenance",
                table: "work_order");

            migrationBuilder.DropCheckConstraint(
                name: "ck_work_order_schedule",
                schema: "maintenance",
                table: "work_order");

            migrationBuilder.DropColumn(
                name: "Description",
                schema: "maintenance",
                table: "work_order");

            migrationBuilder.DropColumn(
                name: "DirectorySequence",
                schema: "maintenance",
                table: "work_order");

            migrationBuilder.DropColumn(
                name: "Fields",
                schema: "maintenance",
                table: "work_order");

            migrationBuilder.DropColumn(
                name: "RecordedAt",
                schema: "maintenance",
                table: "work_order");

            migrationBuilder.DropColumn(
                name: "ScheduledAt",
                schema: "maintenance",
                table: "work_order");

            migrationBuilder.DropColumn(
                name: "SchemaId",
                schema: "maintenance",
                table: "work_order");

            migrationBuilder.AlterColumn<Guid>(
                name: "AssigneeId",
                schema: "maintenance",
                table: "work_order",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);
        }
    }
}
