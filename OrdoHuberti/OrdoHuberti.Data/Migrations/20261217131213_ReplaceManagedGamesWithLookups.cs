using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OrdoHuberti.Data.Migrations
{
    /// <inheritdoc />
    public partial class ReplaceManagedGamesWithLookups : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsNenormovana",
                table: "GameSeasons",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "IsNormovana",
                table: "GameSeasons",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            // Přenos dosavadního výběru zvěře z ManagedGames do příznaků na dobách lovu (Kind 0 = Normovaná, 1 = Nenormovaná).
            migrationBuilder.Sql("""
                UPDATE GameSeasons SET IsNormovana = 1 WHERE Id IN (
                    SELECT s.GameSeasonId FROM ManagedGameSpecies s
                    JOIN ManagedGames g ON g.Id = s.ManagedGameId
                    WHERE g.Kind = 0 AND g.IsDeleted = 0);
                UPDATE GameSeasons SET IsNenormovana = 1 WHERE Id IN (
                    SELECT s.GameSeasonId FROM ManagedGameSpecies s
                    JOIN ManagedGames g ON g.Id = s.ManagedGameId
                    WHERE g.Kind = 1 AND g.IsDeleted = 0);
                """);

            migrationBuilder.CreateTable(
                name: "LookupLabels",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    Kind = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    Code = table.Column<int>(type: "INTEGER", nullable: false),
                    Label = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    IsDirty = table.Column<bool>(type: "INTEGER", nullable: false),
                    TenantId = table.Column<Guid>(type: "TEXT", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    IsDeleted = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LookupLabels", x => x.Id);
                    table.ForeignKey(
                        name: "FK_LookupLabels_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_LookupLabels_TenantId",
                table: "LookupLabels",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_LookupLabels_TenantId_Kind_Code",
                table: "LookupLabels",
                columns: new[] { "TenantId", "Kind", "Code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_LookupLabels_TenantId_UpdatedAt",
                table: "LookupLabels",
                columns: new[] { "TenantId", "UpdatedAt" });

            migrationBuilder.DropTable(
                name: "ManagedGameSpecies");

            migrationBuilder.DropTable(
                name: "ManagedGames");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "LookupLabels");

            migrationBuilder.DropColumn(
                name: "IsNenormovana",
                table: "GameSeasons");

            migrationBuilder.DropColumn(
                name: "IsNormovana",
                table: "GameSeasons");

            migrationBuilder.CreateTable(
                name: "ManagedGames",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    IsDeleted = table.Column<bool>(type: "INTEGER", nullable: false),
                    IsDirty = table.Column<bool>(type: "INTEGER", nullable: false),
                    Kind = table.Column<int>(type: "INTEGER", nullable: false),
                    Note = table.Column<string>(type: "TEXT", nullable: true),
                    TenantId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Title = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ManagedGames", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ManagedGames_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ManagedGameSpecies",
                columns: table => new
                {
                    ManagedGameId = table.Column<Guid>(type: "TEXT", nullable: false),
                    GameSeasonId = table.Column<Guid>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ManagedGameSpecies", x => new { x.ManagedGameId, x.GameSeasonId });
                    table.ForeignKey(
                        name: "FK_ManagedGameSpecies_GameSeasons_GameSeasonId",
                        column: x => x.GameSeasonId,
                        principalTable: "GameSeasons",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ManagedGameSpecies_ManagedGames_ManagedGameId",
                        column: x => x.ManagedGameId,
                        principalTable: "ManagedGames",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ManagedGames_TenantId",
                table: "ManagedGames",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_ManagedGames_TenantId_Kind",
                table: "ManagedGames",
                columns: new[] { "TenantId", "Kind" });

            migrationBuilder.CreateIndex(
                name: "IX_ManagedGames_TenantId_UpdatedAt",
                table: "ManagedGames",
                columns: new[] { "TenantId", "UpdatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_ManagedGameSpecies_GameSeasonId",
                table: "ManagedGameSpecies",
                column: "GameSeasonId");
        }
    }
}
