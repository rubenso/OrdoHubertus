using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OrdoHuberti.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddHuntSeasonMergeAgeClasses : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "HuntFromDay",
                table: "GameSeasons",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "HuntFromMonth",
                table: "GameSeasons",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "HuntNote",
                table: "GameSeasons",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "HuntToDay",
                table: "GameSeasons",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "HuntToMonth",
                table: "GameSeasons",
                type: "INTEGER",
                nullable: true);

            // Věkové třídy se slučují do jednoho řádku; testovací data zvěře se zakládají znovu z nového katalogu.
            migrationBuilder.Sql("DELETE FROM Records;");
            migrationBuilder.Sql("DELETE FROM PlanItems;");
            migrationBuilder.Sql("DELETE FROM GameCounts;");
            migrationBuilder.Sql("DELETE FROM FoundGame;");
            migrationBuilder.Sql("DELETE FROM GameSeasons;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "HuntFromDay",
                table: "GameSeasons");

            migrationBuilder.DropColumn(
                name: "HuntFromMonth",
                table: "GameSeasons");

            migrationBuilder.DropColumn(
                name: "HuntNote",
                table: "GameSeasons");

            migrationBuilder.DropColumn(
                name: "HuntToDay",
                table: "GameSeasons");

            migrationBuilder.DropColumn(
                name: "HuntToMonth",
                table: "GameSeasons");
        }
    }
}
