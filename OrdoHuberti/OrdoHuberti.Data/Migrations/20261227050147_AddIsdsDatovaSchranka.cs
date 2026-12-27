using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OrdoHuberti.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddIsdsDatovaSchranka : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "IsdsAccounts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    TenantId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Environment = table.Column<int>(type: "INTEGER", nullable: false),
                    Login = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    ProtectedPassword = table.Column<string>(type: "TEXT", nullable: true),
                    OwnBoxId = table.Column<string>(type: "TEXT", maxLength: 10, nullable: true),
                    OwnBoxName = table.Column<string>(type: "TEXT", nullable: true),
                    DefaultRecipientBoxId = table.Column<string>(type: "TEXT", maxLength: 10, nullable: true),
                    DefaultRecipientName = table.Column<string>(type: "TEXT", nullable: true),
                    LastTestAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    LastTestOk = table.Column<bool>(type: "INTEGER", nullable: true),
                    LastTestMessage = table.Column<string>(type: "TEXT", nullable: true),
                    UpdatedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_IsdsAccounts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_IsdsAccounts_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "IsdsSentMessages",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    TenantId = table.Column<Guid>(type: "TEXT", nullable: false),
                    MessageId = table.Column<string>(type: "TEXT", maxLength: 30, nullable: false),
                    RecipientBoxId = table.Column<string>(type: "TEXT", maxLength: 10, nullable: false),
                    RecipientName = table.Column<string>(type: "TEXT", nullable: true),
                    Subject = table.Column<string>(type: "TEXT", maxLength: 255, nullable: false),
                    Attachments = table.Column<string>(type: "TEXT", nullable: true),
                    SentByMemberId = table.Column<Guid>(type: "TEXT", nullable: true),
                    SentByName = table.Column<string>(type: "TEXT", nullable: true),
                    SentAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    Environment = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_IsdsSentMessages", x => x.Id);
                    table.ForeignKey(
                        name: "FK_IsdsSentMessages_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_IsdsAccounts_TenantId",
                table: "IsdsAccounts",
                column: "TenantId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_IsdsSentMessages_TenantId_SentAt",
                table: "IsdsSentMessages",
                columns: new[] { "TenantId", "SentAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "IsdsAccounts");

            migrationBuilder.DropTable(
                name: "IsdsSentMessages");
        }
    }
}
