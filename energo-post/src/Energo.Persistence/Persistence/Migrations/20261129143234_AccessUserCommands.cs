using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Energo.Persistence.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AccessUserCommands : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropPrimaryKey(
                name: "PK_idempotency",
                schema: "exchange",
                table: "idempotency");

            migrationBuilder.DropIndex(
                name: "EmailIndex",
                schema: "access",
                table: "AspNetUsers");

            migrationBuilder.AddColumn<string>(
                name: "Path",
                schema: "exchange",
                table: "idempotency",
                type: "character varying(500)",
                maxLength: 500,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AlterColumn<string>(
                name: "DisplayName",
                schema: "access",
                table: "AspNetUsers",
                type: "character varying(500)",
                maxLength: 500,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(200)",
                oldMaxLength: 200);

            migrationBuilder.AddColumn<long>(
                name: "Version",
                schema: "access",
                table: "AspNetUsers",
                type: "bigint",
                nullable: false,
                defaultValue: 1L);

            migrationBuilder.AddPrimaryKey(
                name: "PK_idempotency",
                schema: "exchange",
                table: "idempotency",
                columns: new[] { "SubjectId", "OperationId", "Path", "Key" });

            migrationBuilder.CreateIndex(
                name: "EmailIndex",
                schema: "access",
                table: "AspNetUsers",
                column: "NormalizedEmail",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropPrimaryKey(
                name: "PK_idempotency",
                schema: "exchange",
                table: "idempotency");

            migrationBuilder.DropIndex(
                name: "EmailIndex",
                schema: "access",
                table: "AspNetUsers");

            migrationBuilder.DropColumn(
                name: "Path",
                schema: "exchange",
                table: "idempotency");

            migrationBuilder.DropColumn(
                name: "Version",
                schema: "access",
                table: "AspNetUsers");

            migrationBuilder.AlterColumn<string>(
                name: "DisplayName",
                schema: "access",
                table: "AspNetUsers",
                type: "character varying(200)",
                maxLength: 200,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(500)",
                oldMaxLength: 500);

            migrationBuilder.AddPrimaryKey(
                name: "PK_idempotency",
                schema: "exchange",
                table: "idempotency",
                columns: new[] { "SubjectId", "OperationId", "Key" });

            migrationBuilder.CreateIndex(
                name: "EmailIndex",
                schema: "access",
                table: "AspNetUsers",
                column: "NormalizedEmail");
        }
    }
}
