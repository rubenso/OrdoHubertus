using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OrdoHuberti.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddMemberPreferences : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "MemberPreferences",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    TenantId = table.Column<Guid>(type: "TEXT", nullable: false),
                    MemberId = table.Column<Guid>(type: "TEXT", nullable: false),
                    PreferredChannel = table.Column<int>(type: "INTEGER", nullable: false),
                    AllowEmail = table.Column<bool>(type: "INTEGER", nullable: false),
                    AllowSms = table.Column<bool>(type: "INTEGER", nullable: false),
                    AllowWhatsApp = table.Column<bool>(type: "INTEGER", nullable: false),
                    AllowSignal = table.Column<bool>(type: "INTEGER", nullable: false),
                    AllowMessenger = table.Column<bool>(type: "INTEGER", nullable: false),
                    WhatsAppNumber = table.Column<string>(type: "TEXT", maxLength: 20, nullable: true),
                    SignalNumber = table.Column<string>(type: "TEXT", maxLength: 20, nullable: true),
                    MessengerUser = table.Column<string>(type: "TEXT", maxLength: 50, nullable: true),
                    UpdatedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MemberPreferences", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MemberPreferences_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_MemberPreferences_TenantId_MemberId",
                table: "MemberPreferences",
                columns: new[] { "TenantId", "MemberId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "MemberPreferences");
        }
    }
}
