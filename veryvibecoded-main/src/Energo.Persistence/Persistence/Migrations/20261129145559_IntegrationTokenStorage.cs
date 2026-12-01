using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Energo.Persistence.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class IntegrationTokenStorage : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "integration_token",
                schema: "access",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    SubjectId = table.Column<Guid>(type: "uuid", nullable: false),
                    IssuerId = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    TokenHash = table.Column<byte[]>(type: "bytea", nullable: false),
                    Permissions = table.Column<string[]>(type: "text[]", nullable: false),
                    Scope = table.Column<string>(type: "jsonb", nullable: false),
                    IssuedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    RevokedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_integration_token", x => x.Id);
                    table.CheckConstraint("ck_integration_token_hash", "octet_length(\"TokenHash\") = 32");
                    table.CheckConstraint("ck_integration_token_lifetime", "\"IssuedAt\" < \"ExpiresAt\" AND \"ExpiresAt\" - \"IssuedAt\" <= interval '90 days'");
                    table.ForeignKey(
                        name: "FK_integration_token_AspNetUsers_IssuerId",
                        column: x => x.IssuerId,
                        principalSchema: "access",
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_integration_token_AspNetUsers_SubjectId",
                        column: x => x.SubjectId,
                        principalSchema: "access",
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_integration_token_IssuerId",
                schema: "access",
                table: "integration_token",
                column: "IssuerId");

            migrationBuilder.CreateIndex(
                name: "IX_integration_token_SubjectId",
                schema: "access",
                table: "integration_token",
                column: "SubjectId");

            migrationBuilder.CreateIndex(
                name: "IX_integration_token_TokenHash",
                schema: "access",
                table: "integration_token",
                column: "TokenHash",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "integration_token",
                schema: "access");
        }
    }
}
