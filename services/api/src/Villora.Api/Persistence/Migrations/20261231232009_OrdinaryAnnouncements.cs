using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Villora.Api.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class OrdinaryAnnouncements : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "announcements");

            migrationBuilder.CreateTable(
                name: "submissions",
                schema: "announcements",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    VillageId = table.Column<Guid>(type: "uuid", nullable: false),
                    AuthorId = table.Column<Guid>(type: "uuid", nullable: false),
                    RequestId = table.Column<Guid>(type: "uuid", nullable: false),
                    OriginalDigest = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Status = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    Version = table.Column<int>(type: "integer", nullable: false),
                    Language = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    Title = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    Body = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    EffectiveAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    RejectionReason = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_submissions", x => x.Id);
                    table.CheckConstraint("ck_announcement_state", "\"Status\" IN ('draft','submitted','approved','rejected','published','cancelled','archived') AND \"Version\" > 0");
                    table.CheckConstraint("ck_announcement_window", "\"ExpiresAt\" IS NULL OR \"EffectiveAt\" IS NULL OR \"ExpiresAt\" > \"EffectiveAt\"");
                    table.ForeignKey(
                        name: "FK_submissions_residents_AuthorId_VillageId",
                        columns: x => new { x.AuthorId, x.VillageId },
                        principalSchema: "community",
                        principalTable: "residents",
                        principalColumns: new[] { "user_id", "village_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "releases",
                schema: "announcements",
                columns: table => new
                {
                    AnnouncementId = table.Column<Guid>(type: "uuid", nullable: false),
                    PublisherId = table.Column<Guid>(type: "uuid", nullable: false),
                    PublishedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_releases", x => x.AnnouncementId);
                    table.ForeignKey(
                        name: "FK_releases_submissions_AnnouncementId",
                        column: x => x.AnnouncementId,
                        principalSchema: "announcements",
                        principalTable: "submissions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_releases_users_PublisherId",
                        column: x => x.PublisherId,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_releases_PublishedAt_AnnouncementId",
                schema: "announcements",
                table: "releases",
                columns: new[] { "PublishedAt", "AnnouncementId" });

            migrationBuilder.CreateIndex(
                name: "IX_releases_PublisherId",
                schema: "announcements",
                table: "releases",
                column: "PublisherId");

            migrationBuilder.CreateIndex(
                name: "IX_submissions_AuthorId_RequestId",
                schema: "announcements",
                table: "submissions",
                columns: new[] { "AuthorId", "RequestId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_submissions_AuthorId_VillageId",
                schema: "announcements",
                table: "submissions",
                columns: new[] { "AuthorId", "VillageId" });

            migrationBuilder.CreateIndex(
                name: "IX_submissions_VillageId_AuthorId_CreatedAt_Id",
                schema: "announcements",
                table: "submissions",
                columns: new[] { "VillageId", "AuthorId", "CreatedAt", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_submissions_VillageId_Status_CreatedAt_Id",
                schema: "announcements",
                table: "submissions",
                columns: new[] { "VillageId", "Status", "CreatedAt", "Id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "releases",
                schema: "announcements");

            migrationBuilder.DropTable(
                name: "submissions",
                schema: "announcements");
        }
    }
}
