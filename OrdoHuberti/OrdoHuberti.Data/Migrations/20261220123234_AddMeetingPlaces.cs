using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OrdoHuberti.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddMeetingPlaces : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "MeetingPlaces",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    Name = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    IsDefault = table.Column<bool>(type: "INTEGER", nullable: false),
                    IsDirty = table.Column<bool>(type: "INTEGER", nullable: false),
                    TenantId = table.Column<Guid>(type: "TEXT", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    IsDeleted = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MeetingPlaces", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MeetingPlaces_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_MeetingPlaces_TenantId",
                table: "MeetingPlaces",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_MeetingPlaces_TenantId_UpdatedAt",
                table: "MeetingPlaces",
                columns: new[] { "TenantId", "UpdatedAt" });

            // Dosavadní místa akcí se stanou položkami číselníku Místa srazu (žádná není výchozí).
            migrationBuilder.Sql(@"
INSERT INTO MeetingPlaces (Id, Name, IsDefault, IsDirty, TenantId, UpdatedAt, IsDeleted)
SELECT lower(hex(randomblob(4))) || '-' || lower(hex(randomblob(2))) || '-4' || substr(lower(hex(randomblob(2))), 2) || '-' ||
       substr('89ab', abs(random()) % 4 + 1, 1) || substr(lower(hex(randomblob(2))), 2) || '-' || lower(hex(randomblob(6))),
       Place, 0, 0, TenantId, datetime('now'), 0
FROM (SELECT TenantId, trim(Location) AS Place FROM Events
      WHERE IsDeleted = 0 AND Location IS NOT NULL AND trim(Location) <> ''
      GROUP BY TenantId, trim(Location));");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "MeetingPlaces");
        }
    }
}
