using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OrdoHuberti.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddGroundProfile : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "HolderAddress",
                table: "Grounds",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "HolderContact",
                table: "Grounds",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "HolderIco",
                table: "Grounds",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "HolderName",
                table: "Grounds",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Municipality",
                table: "Grounds",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "UserAddress",
                table: "Grounds",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "UserContact",
                table: "Grounds",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "UserIco",
                table: "Grounds",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "UserName",
                table: "Grounds",
                type: "TEXT",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "HolderAddress",
                table: "Grounds");

            migrationBuilder.DropColumn(
                name: "HolderContact",
                table: "Grounds");

            migrationBuilder.DropColumn(
                name: "HolderIco",
                table: "Grounds");

            migrationBuilder.DropColumn(
                name: "HolderName",
                table: "Grounds");

            migrationBuilder.DropColumn(
                name: "Municipality",
                table: "Grounds");

            migrationBuilder.DropColumn(
                name: "UserAddress",
                table: "Grounds");

            migrationBuilder.DropColumn(
                name: "UserContact",
                table: "Grounds");

            migrationBuilder.DropColumn(
                name: "UserIco",
                table: "Grounds");

            migrationBuilder.DropColumn(
                name: "UserName",
                table: "Grounds");
        }
    }
}
