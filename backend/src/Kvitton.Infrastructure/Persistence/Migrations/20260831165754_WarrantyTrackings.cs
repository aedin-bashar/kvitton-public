using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Kvitton.Infrastructure.Persistence.Migrations;

public partial class WarrantyTrackings : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "WarrantyTrackings",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                ReceiptId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                ReceiptItemId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                ProductName = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                WarrantyMonths = table.Column<int>(type: "int", nullable: false),
                PurchaseDate = table.Column<DateOnly>(type: "date", nullable: false),
                ExpiresOn = table.Column<DateOnly>(type: "date", nullable: false),
                ReminderSentAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                Note = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_WarrantyTrackings", x => x.Id);
                table.ForeignKey(
                    name: "FK_WarrantyTrackings_Receipts_ReceiptId",
                    column: x => x.ReceiptId,
                    principalTable: "Receipts",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_WarrantyTrackings_Users_UserId",
                    column: x => x.UserId,
                    principalTable: "Users",
                    principalColumn: "Id");
            });

        migrationBuilder.CreateIndex(
            name: "IX_WarrantyTrackings_ReceiptId",
            table: "WarrantyTrackings",
            column: "ReceiptId");

        migrationBuilder.CreateIndex(
            name: "IX_WarrantyTrackings_UserId",
            table: "WarrantyTrackings",
            column: "UserId");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "WarrantyTrackings");
    }
}
