using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OrdoHuberti.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddLece : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Lece",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    Name = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    PolygonGeoJson = table.Column<string>(type: "TEXT", nullable: true),
                    AreaHa = table.Column<double>(type: "REAL", nullable: false),
                    FieldPercent = table.Column<double>(type: "REAL", nullable: false),
                    ForestPercent = table.Column<double>(type: "REAL", nullable: false),
                    WaterPercent = table.Column<double>(type: "REAL", nullable: false),
                    OtherPercent = table.Column<double>(type: "REAL", nullable: false),
                    IsDirty = table.Column<bool>(type: "INTEGER", nullable: false),
                    TenantId = table.Column<Guid>(type: "TEXT", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    IsDeleted = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Lece", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Lece_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Lece_TenantId",
                table: "Lece",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_Lece_TenantId_UpdatedAt",
                table: "Lece",
                columns: new[] { "TenantId", "UpdatedAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Lece");
        }
    }
}
