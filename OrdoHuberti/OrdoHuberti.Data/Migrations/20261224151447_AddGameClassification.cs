using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OrdoHuberti.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddGameClassification : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "CausesDamage",
                table: "GameSeasons",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "IsProtected",
                table: "GameSeasons",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "LegalStatus",
                table: "GameSeasons",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "PlanGroup",
                table: "GameSeasons",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CausesDamage",
                table: "GameSeasons");

            migrationBuilder.DropColumn(
                name: "IsProtected",
                table: "GameSeasons");

            migrationBuilder.DropColumn(
                name: "LegalStatus",
                table: "GameSeasons");

            migrationBuilder.DropColumn(
                name: "PlanGroup",
                table: "GameSeasons");
        }
    }
}
