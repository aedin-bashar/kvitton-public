using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Kvitton.Infrastructure.Persistence.Migrations;

public partial class ReceiptDuplicateFlags : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "ReceiptDuplicateFlags",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                ReceiptId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                MatchedReceiptId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                MatchKind = table.Column<byte>(type: "tinyint", nullable: false),
                Score = table.Column<decimal>(type: "decimal(5,4)", nullable: false),
                DetectedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                Resolution = table.Column<byte>(type: "tinyint", nullable: false),
                ResolvedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ReceiptDuplicateFlags", x => x.Id);
                table.ForeignKey(
                    name: "FK_ReceiptDuplicateFlags_Receipts_MatchedReceiptId",
                    column: x => x.MatchedReceiptId,
                    principalTable: "Receipts",
                    principalColumn: "Id");
                table.ForeignKey(
                    name: "FK_ReceiptDuplicateFlags_Receipts_ReceiptId",
                    column: x => x.ReceiptId,
                    principalTable: "Receipts",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_ReceiptDuplicateFlags_MatchedReceiptId",
            table: "ReceiptDuplicateFlags",
            column: "MatchedReceiptId");

        migrationBuilder.CreateIndex(
            name: "IX_ReceiptDuplicateFlags_ReceiptId",
            table: "ReceiptDuplicateFlags",
            column: "ReceiptId");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "ReceiptDuplicateFlags");
    }
}
