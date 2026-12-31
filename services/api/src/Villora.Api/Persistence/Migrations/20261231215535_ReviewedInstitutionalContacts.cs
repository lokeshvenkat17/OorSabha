using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Villora.Api.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ReviewedInstitutionalContacts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "directory");

            migrationBuilder.CreateTable(
                name: "contact_revisions",
                schema: "directory",
                columns: table => new
                {
                    VillageId = table.Column<Guid>(type: "uuid", nullable: false),
                    ContactId = table.Column<Guid>(type: "uuid", nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false),
                    Category = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Institution = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    OfficeLandline = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    SourceUrl = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    PublicationBasis = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    NextReviewAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Author = table.Column<Guid>(type: "uuid", nullable: false),
                    Reviewer = table.Column<Guid>(type: "uuid", nullable: true),
                    ReviewedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_contact_revisions", x => new { x.VillageId, x.ContactId, x.Revision });
                    table.ForeignKey(
                        name: "FK_contact_revisions_revenue_villages_VillageId",
                        column: x => x.VillageId,
                        principalSchema: "geo",
                        principalTable: "revenue_villages",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_contact_revisions_VillageId_ContactId",
                schema: "directory",
                table: "contact_revisions",
                columns: new[] { "VillageId", "ContactId" },
                unique: true,
                filter: "\"State\" = 'published'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "contact_revisions",
                schema: "directory");
        }
    }
}
