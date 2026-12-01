using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Energo.Persistence.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RegistryAttendance : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "occupancy",
                schema: "registry",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    BranchId = table.Column<Guid>(type: "uuid", nullable: false),
                    EffectiveFrom = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    EffectiveTo = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    DirectorySequence = table.Column<long>(type: "bigint", nullable: false, defaultValueSql: "nextval('access.directory_sequence')"),
                    Revisions = table.Column<string>(type: "jsonb", nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false),
                    Archived = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_occupancy", x => x.Id);
                    table.CheckConstraint("ck_occupancy_period", "\"EffectiveFrom\" < \"EffectiveTo\"");
                    table.CheckConstraint("ck_occupancy_version", "\"Version\" > 0");
                    table.ForeignKey(
                        name: "FK_occupancy_branch_BranchId",
                        column: x => x.BranchId,
                        principalSchema: "registry",
                        principalTable: "branch",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_occupancy_BranchId_DirectorySequence",
                schema: "registry",
                table: "occupancy",
                columns: new[] { "BranchId", "DirectorySequence" });
            migrationBuilder.Sql("""
                ALTER TABLE registry.occupancy ADD CONSTRAINT ex_occupancy_active_period
                EXCLUDE USING gist ("BranchId" WITH =, tstzrange("EffectiveFrom", "EffectiveTo", '[)') WITH &&)
                WHERE (NOT "Archived");
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "occupancy",
                schema: "registry");
        }
    }
}
