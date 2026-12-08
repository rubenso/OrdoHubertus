using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OrdoHuberti.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddGroundMap : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "BoundaryGeoJson",
                table: "Grounds",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "MapLatitude",
                table: "Grounds",
                type: "REAL",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "MapLongitude",
                table: "Grounds",
                type: "REAL",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "MapZoom",
                table: "Grounds",
                type: "INTEGER",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "BoundaryGeoJson",
                table: "Grounds");

            migrationBuilder.DropColumn(
                name: "MapLatitude",
                table: "Grounds");

            migrationBuilder.DropColumn(
                name: "MapLongitude",
                table: "Grounds");

            migrationBuilder.DropColumn(
                name: "MapZoom",
                table: "Grounds");
        }
    }
}
