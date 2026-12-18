using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OrdoHuberti.Data.Migrations
{
    /// <inheritdoc />
    public partial class GameFromSeasonList : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Zvěř se nově odkazuje na řádek seznamu Doby lovu (GameId); původní testovací data nelze převést.
            // GameSeasons se maže, aby je při startu znovu založil nový katalog.
            migrationBuilder.Sql("DELETE FROM Records;");
            migrationBuilder.Sql("DELETE FROM PlanItems;");
            migrationBuilder.Sql("DELETE FROM GameCounts;");
            migrationBuilder.Sql("DELETE FROM FoundGame;");
            migrationBuilder.Sql("DELETE FROM GameSeasons;");
            migrationBuilder.Sql("DELETE FROM LookupLabels WHERE Kind = 'Sex';");

            migrationBuilder.DropIndex(
                name: "IX_PlanItems_TenantId_Year_Species_Sex",
                table: "PlanItems");

            migrationBuilder.DropColumn(
                name: "Sex",
                table: "Records");

            migrationBuilder.DropColumn(
                name: "Species",
                table: "Records");

            migrationBuilder.DropColumn(
                name: "Sex",
                table: "PlanItems");

            migrationBuilder.DropColumn(
                name: "Species",
                table: "PlanItems");

            migrationBuilder.DropColumn(
                name: "Sex",
                table: "GameCounts");

            migrationBuilder.DropColumn(
                name: "Species",
                table: "GameCounts");

            migrationBuilder.DropColumn(
                name: "Sex",
                table: "FoundGame");

            migrationBuilder.DropColumn(
                name: "Species",
                table: "FoundGame");

            migrationBuilder.DropColumn(
                name: "Species",
                table: "Damages");

            migrationBuilder.AddColumn<Guid>(
                name: "GameId",
                table: "Records",
                type: "TEXT",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<Guid>(
                name: "GameId",
                table: "PlanItems",
                type: "TEXT",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<Guid>(
                name: "GameId",
                table: "GameCounts",
                type: "TEXT",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<Guid>(
                name: "GameId",
                table: "FoundGame",
                type: "TEXT",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<string>(
                name: "SpeciesName",
                table: "Damages",
                type: "TEXT",
                maxLength: 200,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_PlanItems_TenantId_Year_GameId",
                table: "PlanItems",
                columns: new[] { "TenantId", "Year", "GameId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_PlanItems_TenantId_Year_GameId",
                table: "PlanItems");

            migrationBuilder.DropColumn(
                name: "GameId",
                table: "Records");

            migrationBuilder.DropColumn(
                name: "GameId",
                table: "PlanItems");

            migrationBuilder.DropColumn(
                name: "GameId",
                table: "GameCounts");

            migrationBuilder.DropColumn(
                name: "GameId",
                table: "FoundGame");

            migrationBuilder.DropColumn(
                name: "SpeciesName",
                table: "Damages");

            migrationBuilder.AddColumn<int>(
                name: "Sex",
                table: "Records",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "Species",
                table: "Records",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "Sex",
                table: "PlanItems",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "Species",
                table: "PlanItems",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "Sex",
                table: "GameCounts",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "Species",
                table: "GameCounts",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "Sex",
                table: "FoundGame",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "Species",
                table: "FoundGame",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "Species",
                table: "Damages",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_PlanItems_TenantId_Year_Species_Sex",
                table: "PlanItems",
                columns: new[] { "TenantId", "Year", "Species", "Sex" },
                unique: true);
        }
    }
}
