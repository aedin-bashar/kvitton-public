using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Kvitton.Infrastructure.Persistence.Migrations;

public partial class ExtractedReceiptData : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "CurrencyCode",
            table: "Receipts",
            type: "char(3)",
            nullable: true);

        migrationBuilder.AddColumn<decimal>(
            name: "MerchantNameConfidence",
            table: "Receipts",
            type: "decimal(5,4)",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "MerchantNameOriginalText",
            table: "Receipts",
            type: "nvarchar(200)",
            maxLength: 200,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "MerchantNameRaw",
            table: "Receipts",
            type: "nvarchar(200)",
            maxLength: 200,
            nullable: true);

        migrationBuilder.AddColumn<bool>(
            name: "MerchantNameWasUserCorrected",
            table: "Receipts",
            type: "bit",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<decimal>(
            name: "SubtotalAmount",
            table: "Receipts",
            type: "decimal(18,2)",
            nullable: true);

        migrationBuilder.AddColumn<decimal>(
            name: "SubtotalConfidence",
            table: "Receipts",
            type: "decimal(5,4)",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "SubtotalOriginalText",
            table: "Receipts",
            type: "nvarchar(200)",
            maxLength: 200,
            nullable: true);

        migrationBuilder.AddColumn<bool>(
            name: "SubtotalWasUserCorrected",
            table: "Receipts",
            type: "bit",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<decimal>(
            name: "TaxAmount",
            table: "Receipts",
            type: "decimal(18,2)",
            nullable: true);

        migrationBuilder.AddColumn<decimal>(
            name: "TaxConfidence",
            table: "Receipts",
            type: "decimal(5,4)",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "TaxOriginalText",
            table: "Receipts",
            type: "nvarchar(200)",
            maxLength: 200,
            nullable: true);

        migrationBuilder.AddColumn<bool>(
            name: "TaxWasUserCorrected",
            table: "Receipts",
            type: "bit",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<decimal>(
            name: "TipAmount",
            table: "Receipts",
            type: "decimal(18,2)",
            nullable: true);

        migrationBuilder.AddColumn<decimal>(
            name: "TipConfidence",
            table: "Receipts",
            type: "decimal(5,4)",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "TipOriginalText",
            table: "Receipts",
            type: "nvarchar(200)",
            maxLength: 200,
            nullable: true);

        migrationBuilder.AddColumn<bool>(
            name: "TipWasUserCorrected",
            table: "Receipts",
            type: "bit",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<decimal>(
            name: "TotalAmount",
            table: "Receipts",
            type: "decimal(18,2)",
            nullable: true);

        migrationBuilder.AddColumn<decimal>(
            name: "TotalConfidence",
            table: "Receipts",
            type: "decimal(5,4)",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "TotalOriginalText",
            table: "Receipts",
            type: "nvarchar(200)",
            maxLength: 200,
            nullable: true);

        migrationBuilder.AddColumn<bool>(
            name: "TotalWasUserCorrected",
            table: "Receipts",
            type: "bit",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<DateOnly>(
            name: "TransactionDate",
            table: "Receipts",
            type: "date",
            nullable: true);

        migrationBuilder.AddColumn<decimal>(
            name: "TransactionDateConfidence",
            table: "Receipts",
            type: "decimal(5,4)",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "TransactionDateOriginalText",
            table: "Receipts",
            type: "nvarchar(200)",
            maxLength: 200,
            nullable: true);

        migrationBuilder.AddColumn<bool>(
            name: "TransactionDateWasUserCorrected",
            table: "Receipts",
            type: "bit",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<TimeOnly>(
            name: "TransactionTime",
            table: "Receipts",
            type: "time",
            nullable: true);

        migrationBuilder.AddColumn<decimal>(
            name: "TransactionTimeConfidence",
            table: "Receipts",
            type: "decimal(5,4)",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "TransactionTimeOriginalText",
            table: "Receipts",
            type: "nvarchar(200)",
            maxLength: 200,
            nullable: true);

        migrationBuilder.AddColumn<bool>(
            name: "TransactionTimeWasUserCorrected",
            table: "Receipts",
            type: "bit",
            nullable: false,
            defaultValue: false);

        migrationBuilder.CreateIndex(
            name: "IX_Receipts_UserId_TransactionDate",
            table: "Receipts",
            columns: new[] { "UserId", "TransactionDate" },
            descending: new[] { false, true });
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_Receipts_UserId_TransactionDate",
            table: "Receipts");

        migrationBuilder.DropColumn(
            name: "CurrencyCode",
            table: "Receipts");

        migrationBuilder.DropColumn(
            name: "MerchantNameConfidence",
            table: "Receipts");

        migrationBuilder.DropColumn(
            name: "MerchantNameOriginalText",
            table: "Receipts");

        migrationBuilder.DropColumn(
            name: "MerchantNameRaw",
            table: "Receipts");

        migrationBuilder.DropColumn(
            name: "MerchantNameWasUserCorrected",
            table: "Receipts");

        migrationBuilder.DropColumn(
            name: "SubtotalAmount",
            table: "Receipts");

        migrationBuilder.DropColumn(
            name: "SubtotalConfidence",
            table: "Receipts");

        migrationBuilder.DropColumn(
            name: "SubtotalOriginalText",
            table: "Receipts");

        migrationBuilder.DropColumn(
            name: "SubtotalWasUserCorrected",
            table: "Receipts");

        migrationBuilder.DropColumn(
            name: "TaxAmount",
            table: "Receipts");

        migrationBuilder.DropColumn(
            name: "TaxConfidence",
            table: "Receipts");

        migrationBuilder.DropColumn(
            name: "TaxOriginalText",
            table: "Receipts");

        migrationBuilder.DropColumn(
            name: "TaxWasUserCorrected",
            table: "Receipts");

        migrationBuilder.DropColumn(
            name: "TipAmount",
            table: "Receipts");

        migrationBuilder.DropColumn(
            name: "TipConfidence",
            table: "Receipts");

        migrationBuilder.DropColumn(
            name: "TipOriginalText",
            table: "Receipts");

        migrationBuilder.DropColumn(
            name: "TipWasUserCorrected",
            table: "Receipts");

        migrationBuilder.DropColumn(
            name: "TotalAmount",
            table: "Receipts");

        migrationBuilder.DropColumn(
            name: "TotalConfidence",
            table: "Receipts");

        migrationBuilder.DropColumn(
            name: "TotalOriginalText",
            table: "Receipts");

        migrationBuilder.DropColumn(
            name: "TotalWasUserCorrected",
            table: "Receipts");

        migrationBuilder.DropColumn(
            name: "TransactionDate",
            table: "Receipts");

        migrationBuilder.DropColumn(
            name: "TransactionDateConfidence",
            table: "Receipts");

        migrationBuilder.DropColumn(
            name: "TransactionDateOriginalText",
            table: "Receipts");

        migrationBuilder.DropColumn(
            name: "TransactionDateWasUserCorrected",
            table: "Receipts");

        migrationBuilder.DropColumn(
            name: "TransactionTime",
            table: "Receipts");

        migrationBuilder.DropColumn(
            name: "TransactionTimeConfidence",
            table: "Receipts");

        migrationBuilder.DropColumn(
            name: "TransactionTimeOriginalText",
            table: "Receipts");

        migrationBuilder.DropColumn(
            name: "TransactionTimeWasUserCorrected",
            table: "Receipts");
    }
}
