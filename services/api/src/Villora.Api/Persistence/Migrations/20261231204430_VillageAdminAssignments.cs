using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Villora.Api.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class VillageAdminAssignments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "AuthenticatedAt",
                schema: "administration",
                table: "platform_staff",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "village_admin_changes",
                schema: "administration",
                columns: table => new
                {
                    VillageId = table.Column<Guid>(type: "uuid", nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false),
                    Added = table.Column<Guid>(type: "uuid", nullable: true),
                    Removed = table.Column<Guid>(type: "uuid", nullable: true),
                    Actor = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    RequestId = table.Column<Guid>(type: "uuid", nullable: false),
                    Reason = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    CorrelationId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    At = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_village_admin_changes", x => new { x.VillageId, x.Version });
                });

            migrationBuilder.CreateTable(
                name: "village_admins",
                schema: "administration",
                columns: table => new
                {
                    VillageId = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_village_admins", x => new { x.VillageId, x.UserId });
                    table.ForeignKey(
                        name: "FK_village_admins_revenue_villages_VillageId",
                        column: x => x.VillageId,
                        principalSchema: "geo",
                        principalTable: "revenue_villages",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_village_admins_users_UserId",
                        column: x => x.UserId,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_village_admin_changes_Actor_RequestId",
                schema: "administration",
                table: "village_admin_changes",
                columns: new[] { "Actor", "RequestId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_village_admins_UserId",
                schema: "administration",
                table: "village_admins",
                column: "UserId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "village_admin_changes",
                schema: "administration");

            migrationBuilder.DropTable(
                name: "village_admins",
                schema: "administration");

            migrationBuilder.DropColumn(
                name: "AuthenticatedAt",
                schema: "administration",
                table: "platform_staff");
        }
    }
}
