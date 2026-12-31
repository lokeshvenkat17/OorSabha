using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Villora.Api.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CommunityLifecycle : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "community_lifecycle",
                schema: "administration",
                columns: table => new
                {
                    VillageId = table.Column<Guid>(type: "uuid", nullable: false),
                    State = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_community_lifecycle", x => x.VillageId);
                    table.CheckConstraint("ck_lifecycle_state", "\"State\" IN ('draft','active-unpublished','active-public','suspended')");
                    table.CheckConstraint("ck_lifecycle_version", "\"Version\" > 0");
                    table.ForeignKey(
                        name: "FK_community_lifecycle_revenue_villages_VillageId",
                        column: x => x.VillageId,
                        principalSchema: "geo",
                        principalTable: "revenue_villages",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "community_lifecycle",
                schema: "administration");
        }
    }
}
