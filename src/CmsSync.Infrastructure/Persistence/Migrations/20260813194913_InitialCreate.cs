using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CmsSync.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        private static readonly string[] CmsEventRecordIndexColumns = ["EntityId", "OccurredAt"];
        private static readonly string[] ContentEntityIndexColumns = ["IsCmsPublished", "IsLocallyDisabled"];

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "CmsEventRecords",
                columns: table => new
                {
                    Id = table.Column<long>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Fingerprint = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    EntityId = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    Type = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    Version = table.Column<int>(type: "INTEGER", nullable: true),
                    OccurredAt = table.Column<long>(type: "INTEGER", nullable: false),
                    ProcessedAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: false),
                    Outcome = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CmsEventRecords", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ContentEntities",
                columns: table => new
                {
                    Id = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    LatestPublishedVersion = table.Column<int>(type: "INTEGER", nullable: true),
                    LatestObservedVersion = table.Column<int>(type: "INTEGER", nullable: false),
                    LatestPublishedPayloadJson = table.Column<string>(type: "TEXT", nullable: true),
                    IsCmsPublished = table.Column<bool>(type: "INTEGER", nullable: false),
                    IsLocallyDisabled = table.Column<bool>(type: "INTEGER", nullable: false),
                    LastCmsStateChangedAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ContentEntities", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ContentRevisions",
                columns: table => new
                {
                    EntityId = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    Version = table.Column<int>(type: "INTEGER", nullable: false),
                    PayloadJson = table.Column<string>(type: "TEXT", nullable: false),
                    WasPublished = table.Column<bool>(type: "INTEGER", nullable: false),
                    PublishedAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: true),
                    UnpublishedAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: true),
                    LastObservedAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ContentRevisions", x => new { x.EntityId, x.Version });
                    table.ForeignKey(
                        name: "FK_ContentRevisions_ContentEntities_EntityId",
                        column: x => x.EntityId,
                        principalTable: "ContentEntities",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CmsEventRecords_EntityId_OccurredAt",
                table: "CmsEventRecords",
                columns: CmsEventRecordIndexColumns);

            migrationBuilder.CreateIndex(
                name: "IX_CmsEventRecords_Fingerprint",
                table: "CmsEventRecords",
                column: "Fingerprint",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ContentEntities_IsCmsPublished_IsLocallyDisabled",
                table: "ContentEntities",
                columns: ContentEntityIndexColumns);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CmsEventRecords");

            migrationBuilder.DropTable(
                name: "ContentRevisions");

            migrationBuilder.DropTable(
                name: "ContentEntities");
        }
    }
}
