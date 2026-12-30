using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Kvitton.Infrastructure.Persistence.Migrations;

public partial class ReceiptCategorization : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<Guid>(
            name: "CategoryId",
            table: "Receipts",
            type: "uniqueidentifier",
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "CategoryId",
            table: "ReceiptItems",
            type: "uniqueidentifier",
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "IX_Receipts_CategoryId",
            table: "Receipts",
            column: "CategoryId");

        migrationBuilder.CreateIndex(
            name: "IX_ReceiptItems_CategoryId",
            table: "ReceiptItems",
            column: "CategoryId");

        migrationBuilder.AddForeignKey(
            name: "FK_ReceiptItems_Categories_CategoryId",
            table: "ReceiptItems",
            column: "CategoryId",
            principalTable: "Categories",
            principalColumn: "Id",
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "FK_Receipts_Categories_CategoryId",
            table: "Receipts",
            column: "CategoryId",
            principalTable: "Categories",
            principalColumn: "Id",
            onDelete: ReferentialAction.Restrict);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "FK_ReceiptItems_Categories_CategoryId",
            table: "ReceiptItems");

        migrationBuilder.DropForeignKey(
            name: "FK_Receipts_Categories_CategoryId",
            table: "Receipts");

        migrationBuilder.DropIndex(
            name: "IX_Receipts_CategoryId",
            table: "Receipts");

        migrationBuilder.DropIndex(
            name: "IX_ReceiptItems_CategoryId",
            table: "ReceiptItems");

        migrationBuilder.DropColumn(
            name: "CategoryId",
            table: "Receipts");

        migrationBuilder.DropColumn(
            name: "CategoryId",
            table: "ReceiptItems");
    }
}
