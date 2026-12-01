using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Energo.Persistence.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SessionStorage : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "login_attempt",
                schema: "access",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    AccountHash = table.Column<byte[]>(type: "bytea", nullable: false),
                    AddressHash = table.Column<byte[]>(type: "bytea", nullable: false),
                    AttemptedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_login_attempt", x => x.Id);
                    table.CheckConstraint("ck_login_attempt_account_hash", "octet_length(\"AccountHash\") = 32");
                    table.CheckConstraint("ck_login_attempt_address_hash", "octet_length(\"AddressHash\") = 32");
                });

            migrationBuilder.CreateTable(
                name: "session_family",
                schema: "access",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    SecurityStamp = table.Column<string>(type: "text", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    RevokedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_session_family", x => x.Id);
                    table.CheckConstraint("ck_session_family_lifetime", "\"CreatedAt\" < \"ExpiresAt\"");
                    table.ForeignKey(
                        name: "FK_session_family_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalSchema: "access",
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "refresh_token",
                schema: "access",
                columns: table => new
                {
                    TokenHash = table.Column<byte[]>(type: "bytea", nullable: false),
                    CsrfHash = table.Column<byte[]>(type: "bytea", nullable: false),
                    FamilyId = table.Column<Guid>(type: "uuid", nullable: false),
                    IssuedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UsedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_refresh_token", x => x.TokenHash);
                    table.CheckConstraint("ck_refresh_csrf_hash", "octet_length(\"CsrfHash\") = 32");
                    table.CheckConstraint("ck_refresh_token_hash", "octet_length(\"TokenHash\") = 32");
                    table.CheckConstraint("ck_refresh_token_lifetime", "\"IssuedAt\" < \"ExpiresAt\"");
                    table.ForeignKey(
                        name: "FK_refresh_token_session_family_FamilyId",
                        column: x => x.FamilyId,
                        principalSchema: "access",
                        principalTable: "session_family",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_login_attempt_AccountHash_AttemptedAt",
                schema: "access",
                table: "login_attempt",
                columns: new[] { "AccountHash", "AttemptedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_login_attempt_AddressHash_AttemptedAt",
                schema: "access",
                table: "login_attempt",
                columns: new[] { "AddressHash", "AttemptedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_login_attempt_AttemptedAt",
                schema: "access",
                table: "login_attempt",
                column: "AttemptedAt");

            migrationBuilder.CreateIndex(
                name: "IX_refresh_token_FamilyId",
                schema: "access",
                table: "refresh_token",
                column: "FamilyId",
                unique: true,
                filter: "\"UsedAt\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_session_family_ExpiresAt",
                schema: "access",
                table: "session_family",
                column: "ExpiresAt");

            migrationBuilder.CreateIndex(
                name: "IX_session_family_UserId",
                schema: "access",
                table: "session_family",
                column: "UserId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "login_attempt",
                schema: "access");

            migrationBuilder.DropTable(
                name: "refresh_token",
                schema: "access");

            migrationBuilder.DropTable(
                name: "session_family",
                schema: "access");
        }
    }
}
