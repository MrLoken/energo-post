using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Energo.Persistence.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class OutboxDeliveryLeases : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "AvailableAt",
                schema: "exchange",
                table: "outbox_messages",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "FailedAt",
                schema: "exchange",
                table: "outbox_messages",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LastErrorCode",
                schema: "exchange",
                table: "outbox_messages",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LeaseOwner",
                schema: "exchange",
                table: "outbox_messages",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "LeaseToken",
                schema: "exchange",
                table: "outbox_messages",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_outbox_messages_AvailableAt_OccurredAt_Id",
                schema: "exchange",
                table: "outbox_messages",
                columns: new[] { "AvailableAt", "OccurredAt", "Id" },
                filter: "\"ProcessedAt\" IS NULL AND \"FailedAt\" IS NULL");

            migrationBuilder.AddCheckConstraint(
                name: "ck_outbox_attempts",
                schema: "exchange",
                table: "outbox_messages",
                sql: "\"Attempts\" >= 0");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_outbox_messages_AvailableAt_OccurredAt_Id",
                schema: "exchange",
                table: "outbox_messages");

            migrationBuilder.DropCheckConstraint(
                name: "ck_outbox_attempts",
                schema: "exchange",
                table: "outbox_messages");

            migrationBuilder.DropColumn(
                name: "AvailableAt",
                schema: "exchange",
                table: "outbox_messages");

            migrationBuilder.DropColumn(
                name: "FailedAt",
                schema: "exchange",
                table: "outbox_messages");

            migrationBuilder.DropColumn(
                name: "LastErrorCode",
                schema: "exchange",
                table: "outbox_messages");

            migrationBuilder.DropColumn(
                name: "LeaseOwner",
                schema: "exchange",
                table: "outbox_messages");

            migrationBuilder.DropColumn(
                name: "LeaseToken",
                schema: "exchange",
                table: "outbox_messages");
        }
    }
}
