using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OrdoHuberti.Data.Migrations
{
    /// <inheritdoc />
    public partial class RegroupGameSeasons : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Nový katalog zvěře (skupiny, sloučená pohlaví) má jiné řádky; testovací data zvěře se zakládají znovu.
            migrationBuilder.Sql("DELETE FROM Records;");
            migrationBuilder.Sql("DELETE FROM PlanItems;");
            migrationBuilder.Sql("DELETE FROM GameCounts;");
            migrationBuilder.Sql("DELETE FROM FoundGame;");
            migrationBuilder.Sql("DELETE FROM GameSeasons;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
