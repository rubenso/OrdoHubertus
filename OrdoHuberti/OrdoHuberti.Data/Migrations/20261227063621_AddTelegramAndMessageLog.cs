using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OrdoHuberti.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddTelegramAndMessageLog : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "AllowTelegram",
                table: "MemberPreferences",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<long>(
                name: "TelegramChatId",
                table: "MemberPreferences",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TelegramLinkCode",
                table: "MemberPreferences",
                type: "TEXT",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "TelegramLinkedAt",
                table: "MemberPreferences",
                type: "TEXT",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "MessageLogs",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    TenantId = table.Column<Guid>(type: "TEXT", nullable: false),
                    BatchId = table.Column<Guid>(type: "TEXT", nullable: false),
                    SentByMemberId = table.Column<Guid>(type: "TEXT", nullable: false),
                    MemberId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Channel = table.Column<int>(type: "INTEGER", nullable: false),
                    Status = table.Column<int>(type: "INTEGER", nullable: false),
                    Subject = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true),
                    Detail = table.Column<string>(type: "TEXT", maxLength: 300, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MessageLogs", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MessageLogs_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_MemberPreferences_TelegramLinkCode",
                table: "MemberPreferences",
                column: "TelegramLinkCode");

            migrationBuilder.CreateIndex(
                name: "IX_MessageLogs_BatchId",
                table: "MessageLogs",
                column: "BatchId");

            migrationBuilder.CreateIndex(
                name: "IX_MessageLogs_TenantId_CreatedAt",
                table: "MessageLogs",
                columns: new[] { "TenantId", "CreatedAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "MessageLogs");

            migrationBuilder.DropIndex(
                name: "IX_MemberPreferences_TelegramLinkCode",
                table: "MemberPreferences");

            migrationBuilder.DropColumn(
                name: "AllowTelegram",
                table: "MemberPreferences");

            migrationBuilder.DropColumn(
                name: "TelegramChatId",
                table: "MemberPreferences");

            migrationBuilder.DropColumn(
                name: "TelegramLinkCode",
                table: "MemberPreferences");

            migrationBuilder.DropColumn(
                name: "TelegramLinkedAt",
                table: "MemberPreferences");
        }
    }
}
