using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Kvitton.Infrastructure.Persistence.Migrations;

public partial class ReceiptItemNormalisedNameIndex : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateIndex(
            name: "IX_ReceiptItems_NormalisedName",
            table: "ReceiptItems",
            column: "NormalisedName")
            .Annotation("SqlServer:Include", new[] { "ReceiptId", "Description", "Quantity", "UnitPrice", "TotalPrice" });
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_ReceiptItems_NormalisedName",
            table: "ReceiptItems");
    }
}
