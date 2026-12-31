using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Villora.Api.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CommunityTextParticipation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "moderation");

            migrationBuilder.CreateTable(
                name: "entries",
                schema: "community",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    VillageId = table.Column<Guid>(type: "uuid", nullable: false),
                    ParentId = table.Column<Guid>(type: "uuid", nullable: true),
                    AuthorId = table.Column<Guid>(type: "uuid", nullable: false),
                    RequestId = table.Column<Guid>(type: "uuid", nullable: false),
                    OriginalDigest = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Body = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    HiddenAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_entries", x => x.Id);
                    table.UniqueConstraint("AK_entries_Id_VillageId", x => new { x.Id, x.VillageId });
                    table.ForeignKey(
                        name: "FK_entries_entries_ParentId_VillageId",
                        columns: x => new { x.ParentId, x.VillageId },
                        principalSchema: "community",
                        principalTable: "entries",
                        principalColumns: new[] { "Id", "VillageId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_entries_residents_AuthorId_VillageId",
                        columns: x => new { x.AuthorId, x.VillageId },
                        principalSchema: "community",
                        principalTable: "residents",
                        principalColumns: new[] { "user_id", "village_id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "participation_windows",
                schema: "community",
                columns: table => new
                {
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    Until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Used = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_participation_windows", x => x.UserId);
                    table.ForeignKey(
                        name: "FK_participation_windows_users_UserId",
                        column: x => x.UserId,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "acknowledgements",
                schema: "community",
                columns: table => new
                {
                    PostId = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_acknowledgements", x => new { x.PostId, x.UserId });
                    table.ForeignKey(
                        name: "FK_acknowledgements_entries_PostId",
                        column: x => x.PostId,
                        principalSchema: "community",
                        principalTable: "entries",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_acknowledgements_users_UserId",
                        column: x => x.UserId,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "text_reports",
                schema: "moderation",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    VillageId = table.Column<Guid>(type: "uuid", nullable: false),
                    TargetId = table.Column<Guid>(type: "uuid", nullable: false),
                    ReporterId = table.Column<Guid>(type: "uuid", nullable: false),
                    RequestId = table.Column<Guid>(type: "uuid", nullable: false),
                    Category = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Decision = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: true),
                    Ticket = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_text_reports", x => x.Id);
                    table.ForeignKey(
                        name: "FK_text_reports_entries_TargetId_VillageId",
                        columns: x => new { x.TargetId, x.VillageId },
                        principalSchema: "community",
                        principalTable: "entries",
                        principalColumns: new[] { "Id", "VillageId" },
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_text_reports_residents_ReporterId_VillageId",
                        columns: x => new { x.ReporterId, x.VillageId },
                        principalSchema: "community",
                        principalTable: "residents",
                        principalColumns: new[] { "user_id", "village_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_acknowledgements_UserId",
                schema: "community",
                table: "acknowledgements",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_entries_AuthorId_CreatedAt",
                schema: "community",
                table: "entries",
                columns: new[] { "AuthorId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_entries_AuthorId_RequestId",
                schema: "community",
                table: "entries",
                columns: new[] { "AuthorId", "RequestId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_entries_AuthorId_VillageId",
                schema: "community",
                table: "entries",
                columns: new[] { "AuthorId", "VillageId" });

            migrationBuilder.CreateIndex(
                name: "IX_entries_ParentId_VillageId",
                schema: "community",
                table: "entries",
                columns: new[] { "ParentId", "VillageId" });

            migrationBuilder.CreateIndex(
                name: "IX_entries_VillageId_ParentId_CreatedAt_Id",
                schema: "community",
                table: "entries",
                columns: new[] { "VillageId", "ParentId", "CreatedAt", "Id" },
                filter: "\"HiddenAt\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_text_reports_ReporterId_RequestId",
                schema: "moderation",
                table: "text_reports",
                columns: new[] { "ReporterId", "RequestId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_text_reports_ReporterId_TargetId",
                schema: "moderation",
                table: "text_reports",
                columns: new[] { "ReporterId", "TargetId" },
                unique: true,
                filter: "\"Decision\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_text_reports_ReporterId_VillageId",
                schema: "moderation",
                table: "text_reports",
                columns: new[] { "ReporterId", "VillageId" });

            migrationBuilder.CreateIndex(
                name: "IX_text_reports_TargetId_VillageId",
                schema: "moderation",
                table: "text_reports",
                columns: new[] { "TargetId", "VillageId" });

            migrationBuilder.CreateIndex(
                name: "IX_text_reports_VillageId_CreatedAt_Id",
                schema: "moderation",
                table: "text_reports",
                columns: new[] { "VillageId", "CreatedAt", "Id" },
                filter: "\"Decision\" IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "acknowledgements",
                schema: "community");

            migrationBuilder.DropTable(
                name: "participation_windows",
                schema: "community");

            migrationBuilder.DropTable(
                name: "text_reports",
                schema: "moderation");

            migrationBuilder.DropTable(
                name: "entries",
                schema: "community");
        }
    }
}
