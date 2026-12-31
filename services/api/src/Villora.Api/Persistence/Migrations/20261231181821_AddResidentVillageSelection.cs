using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Villora.Api.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddResidentVillageSelection : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "community");

            migrationBuilder.CreateTable(
                name: "residents",
                schema: "community",
                columns: table => new
                {
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    village_id = table.Column<Guid>(type: "uuid", nullable: false),
                    revoked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_residents", x => new { x.user_id, x.village_id });
                    table.ForeignKey(
                        name: "FK_residents_revenue_villages_village_id",
                        column: x => x.village_id,
                        principalSchema: "geo",
                        principalTable: "revenue_villages",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_residents_users_user_id",
                        column: x => x.user_id,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "village_preferences",
                schema: "community",
                columns: table => new
                {
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    village_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_village_preferences", x => x.user_id);
                    table.ForeignKey(
                        name: "FK_village_preferences_residents_user_id_village_id",
                        columns: x => new { x.user_id, x.village_id },
                        principalSchema: "community",
                        principalTable: "residents",
                        principalColumns: new[] { "user_id", "village_id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_residents_village_id",
                schema: "community",
                table: "residents",
                column: "village_id");

            migrationBuilder.CreateIndex(
                name: "IX_village_preferences_user_id_village_id",
                schema: "community",
                table: "village_preferences",
                columns: new[] { "user_id", "village_id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "village_preferences",
                schema: "community");

            migrationBuilder.DropTable(
                name: "residents",
                schema: "community");
        }
    }
}
