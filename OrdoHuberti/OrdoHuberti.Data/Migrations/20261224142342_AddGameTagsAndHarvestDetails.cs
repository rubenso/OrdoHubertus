using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OrdoHuberti.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddGameTagsAndHarvestDetails : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "CicPoints",
                table: "Records",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Inspector",
                table: "Records",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Medal",
                table: "Records",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "PricePerKg",
                table: "Records",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TagNumber",
                table: "Records",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "VetProtocolNumber",
                table: "Records",
                type: "TEXT",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "GameTags",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    Number = table.Column<string>(type: "TEXT", nullable: false),
                    Year = table.Column<int>(type: "INTEGER", nullable: false),
                    SpeciesName = table.Column<string>(type: "TEXT", nullable: true),
                    MemberId = table.Column<Guid>(type: "TEXT", nullable: true),
                    Note = table.Column<string>(type: "TEXT", nullable: true),
                    IsDirty = table.Column<bool>(type: "INTEGER", nullable: false),
                    TenantId = table.Column<Guid>(type: "TEXT", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    IsDeleted = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_GameTags", x => x.Id);
                    table.ForeignKey(
                        name: "FK_GameTags_Members_MemberId",
                        column: x => x.MemberId,
                        principalTable: "Members",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_GameTags_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_GameTags_MemberId",
                table: "GameTags",
                column: "MemberId");

            migrationBuilder.CreateIndex(
                name: "IX_GameTags_TenantId",
                table: "GameTags",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_GameTags_TenantId_UpdatedAt",
                table: "GameTags",
                columns: new[] { "TenantId", "UpdatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_GameTags_TenantId_Year_Number",
                table: "GameTags",
                columns: new[] { "TenantId", "Year", "Number" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "GameTags");

            migrationBuilder.DropColumn(
                name: "CicPoints",
                table: "Records");

            migrationBuilder.DropColumn(
                name: "Inspector",
                table: "Records");

            migrationBuilder.DropColumn(
                name: "Medal",
                table: "Records");

            migrationBuilder.DropColumn(
                name: "PricePerKg",
                table: "Records");

            migrationBuilder.DropColumn(
                name: "TagNumber",
                table: "Records");

            migrationBuilder.DropColumn(
                name: "VetProtocolNumber",
                table: "Records");
        }
    }
}
