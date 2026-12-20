using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OrdoHuberti.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddHuntPlans : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "HuntPlanLines",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    PlanId = table.Column<Guid>(type: "TEXT", nullable: false),
                    GameId = table.Column<Guid>(type: "TEXT", nullable: false),
                    AgeClass = table.Column<int>(type: "INTEGER", nullable: false),
                    IsRelease = table.Column<bool>(type: "INTEGER", nullable: false),
                    Kop = table.Column<decimal>(type: "TEXT", nullable: true),
                    Min = table.Column<int>(type: "INTEGER", nullable: true),
                    Norm = table.Column<int>(type: "INTEGER", nullable: true),
                    Target = table.Column<int>(type: "INTEGER", nullable: true),
                    Predicted = table.Column<int>(type: "INTEGER", nullable: true),
                    Counted = table.Column<int>(type: "INTEGER", nullable: true),
                    Adjusted = table.Column<int>(type: "INTEGER", nullable: true),
                    Increase = table.Column<int>(type: "INTEGER", nullable: true),
                    SummerBefore = table.Column<int>(type: "INTEGER", nullable: true),
                    Proposed = table.Column<int>(type: "INTEGER", nullable: true),
                    Approved = table.Column<int>(type: "INTEGER", nullable: true),
                    Catch = table.Column<int>(type: "INTEGER", nullable: true),
                    Release = table.Column<int>(type: "INTEGER", nullable: true),
                    NextPredicted = table.Column<int>(type: "INTEGER", nullable: true),
                    LastYearHunt = table.Column<int>(type: "INTEGER", nullable: true),
                    ReportedLast = table.Column<int>(type: "INTEGER", nullable: true),
                    Note = table.Column<string>(type: "TEXT", nullable: true),
                    IsDirty = table.Column<bool>(type: "INTEGER", nullable: false),
                    TenantId = table.Column<Guid>(type: "TEXT", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    IsDeleted = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_HuntPlanLines", x => x.Id);
                    table.ForeignKey(
                        name: "FK_HuntPlanLines_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "HuntPlans",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    YearFrom = table.Column<int>(type: "INTEGER", nullable: false),
                    Status = table.Column<int>(type: "INTEGER", nullable: false),
                    HolderSentOn = table.Column<DateOnly>(type: "TEXT", nullable: true),
                    Opinion = table.Column<int>(type: "INTEGER", nullable: false),
                    SubmittedOn = table.Column<DateOnly>(type: "TEXT", nullable: true),
                    CountSentOn = table.Column<DateOnly>(type: "TEXT", nullable: true),
                    HolderDocsOn = table.Column<DateOnly>(type: "TEXT", nullable: true),
                    Attachments = table.Column<int>(type: "INTEGER", nullable: false),
                    Note = table.Column<string>(type: "TEXT", nullable: true),
                    IsDirty = table.Column<bool>(type: "INTEGER", nullable: false),
                    TenantId = table.Column<Guid>(type: "TEXT", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    IsDeleted = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_HuntPlans", x => x.Id);
                    table.ForeignKey(
                        name: "FK_HuntPlans_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "PlanParameters",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    Code = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    Name = table.Column<string>(type: "TEXT", maxLength: 300, nullable: false),
                    Kind = table.Column<int>(type: "INTEGER", nullable: false),
                    Day = table.Column<int>(type: "INTEGER", nullable: true),
                    Month = table.Column<int>(type: "INTEGER", nullable: true),
                    Date = table.Column<DateOnly>(type: "TEXT", nullable: true),
                    Number = table.Column<decimal>(type: "TEXT", nullable: true),
                    SortOrder = table.Column<int>(type: "INTEGER", nullable: false),
                    Note = table.Column<string>(type: "TEXT", nullable: true),
                    IsDirty = table.Column<bool>(type: "INTEGER", nullable: false),
                    TenantId = table.Column<Guid>(type: "TEXT", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    IsDeleted = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PlanParameters", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PlanParameters_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_HuntPlanLines_TenantId",
                table: "HuntPlanLines",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_HuntPlanLines_TenantId_PlanId",
                table: "HuntPlanLines",
                columns: new[] { "TenantId", "PlanId" });

            migrationBuilder.CreateIndex(
                name: "IX_HuntPlanLines_TenantId_UpdatedAt",
                table: "HuntPlanLines",
                columns: new[] { "TenantId", "UpdatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_HuntPlans_TenantId",
                table: "HuntPlans",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_HuntPlans_TenantId_UpdatedAt",
                table: "HuntPlans",
                columns: new[] { "TenantId", "UpdatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_HuntPlans_TenantId_YearFrom",
                table: "HuntPlans",
                columns: new[] { "TenantId", "YearFrom" });

            migrationBuilder.CreateIndex(
                name: "IX_PlanParameters_TenantId",
                table: "PlanParameters",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_PlanParameters_TenantId_Code",
                table: "PlanParameters",
                columns: new[] { "TenantId", "Code" });

            migrationBuilder.CreateIndex(
                name: "IX_PlanParameters_TenantId_UpdatedAt",
                table: "PlanParameters",
                columns: new[] { "TenantId", "UpdatedAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "HuntPlanLines");

            migrationBuilder.DropTable(
                name: "HuntPlans");

            migrationBuilder.DropTable(
                name: "PlanParameters");
        }
    }
}
