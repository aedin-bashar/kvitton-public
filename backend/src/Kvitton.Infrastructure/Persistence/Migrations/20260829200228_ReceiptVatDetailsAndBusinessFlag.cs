using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Kvitton.Infrastructure.Persistence.Migrations;

public partial class ReceiptVatDetailsAndBusinessFlag : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "IsBusinessExpense",
            table: "Receipts",
            type: "bit",
            nullable: false,
            defaultValue: false);

        migrationBuilder.CreateTable(
            name: "ReceiptVatDetails",
            columns: table => new
            {
                Id = table.Column<int>(type: "int", nullable: false)
                    .Annotation("SqlServer:Identity", "1, 1"),
                Rate = table.Column<decimal>(type: "decimal(5,2)", nullable: true),
                Amount = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                Confidence = table.Column<decimal>(type: "decimal(5,4)", nullable: true),
                ReceiptId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ReceiptVatDetails", x => x.Id);
                table.ForeignKey(
                    name: "FK_ReceiptVatDetails_Receipts_ReceiptId",
                    column: x => x.ReceiptId,
                    principalTable: "Receipts",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_ReceiptVatDetails_ReceiptId",
            table: "ReceiptVatDetails",
            column: "ReceiptId");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "ReceiptVatDetails");

        migrationBuilder.DropColumn(
            name: "IsBusinessExpense",
            table: "Receipts");
    }
}
