using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Energo.Persistence.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class NotificationDirectory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "DirectorySequence",
                schema: "maintenance",
                table: "notification",
                type: "bigint",
                nullable: false,
                defaultValueSql: "nextval('access.directory_sequence')");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "RecordedAt",
                schema: "maintenance",
                table: "notification",
                type: "timestamp with time zone",
                nullable: false,
                defaultValueSql: "CURRENT_TIMESTAMP");

            migrationBuilder.CreateIndex(
                name: "IX_notification_RecipientId_DirectorySequence",
                schema: "maintenance",
                table: "notification",
                columns: new[] { "RecipientId", "DirectorySequence" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_notification_RecipientId_DirectorySequence",
                schema: "maintenance",
                table: "notification");

            migrationBuilder.DropColumn(
                name: "DirectorySequence",
                schema: "maintenance",
                table: "notification");

            migrationBuilder.DropColumn(
                name: "RecordedAt",
                schema: "maintenance",
                table: "notification");
        }
    }
}
