using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Kvitton.Infrastructure.Persistence.Migrations;

public partial class SelectiveReceiptReanalysis : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "AnalysisIssues",
            table: "Receipts",
            type: "int",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<bool>(
            name: "AnalysisProtectedByUser",
            table: "Receipts",
            type: "bit",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<int>(
            name: "AnalysisRevision",
            table: "Receipts",
            type: "int",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "AnalyzedAtUtc",
            table: "Receipts",
            type: "datetimeoffset",
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "RequestedAnalysisRevision",
            table: "Receipts",
            type: "int",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.Sql("""
            UPDATE r SET
                [AnalyzedAtUtc] = a.[FinishedAtUtc],
                [AnalysisProtectedByUser] = CASE WHEN
                    r.[ConfirmedAtUtc] IS NOT NULL OR r.[MerchantNameWasUserCorrected] = 1
                    OR r.[TransactionDateWasUserCorrected] = 1 OR r.[TransactionTimeWasUserCorrected] = 1
                    OR r.[SubtotalWasUserCorrected] = 1 OR r.[TaxWasUserCorrected] = 1
                    OR r.[TipWasUserCorrected] = 1 OR r.[TotalWasUserCorrected] = 1
                    OR a.[FinishedAtUtc] IS NULL OR r.[UpdatedAtUtc] > a.[FinishedAtUtc]
                    OR EXISTS (SELECT 1 FROM [ReceiptItems] i WHERE i.[ReceiptId] = r.[Id] AND i.[WasUserCorrected] = 1)
                    THEN 1 ELSE 0 END,
                [AnalysisIssues] =
                    CASE WHEN r.[MerchantNameRaw] IS NULL THEN 1 ELSE 0 END
                    + CASE WHEN r.[TransactionDate] IS NULL THEN 2 ELSE 0 END
                    + CASE WHEN r.[TotalAmount] IS NULL THEN 4 ELSE 0 END
                    + CASE WHEN r.[MerchantNameConfidence] < 0.90 OR r.[TransactionDateConfidence] < 0.90
                        OR r.[TotalConfidence] < 0.90 THEN 8 ELSE 0 END
                    + CASE WHEN ABS(r.[SubtotalAmount] + r.[TaxAmount] + COALESCE(r.[TipAmount], 0) - r.[TotalAmount]) > 0.01
                        THEN 16 ELSE 0 END
            FROM [Receipts] r
            OUTER APPLY (SELECT MAX(p.[FinishedAtUtc]) AS [FinishedAtUtc]
                FROM [ReceiptProcessingAttempts] p WHERE p.[ReceiptId] = r.[Id]) a;
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        throw new NotSupportedException(
            "Roll back the application while retaining selective-reanalysis metadata. "
            + "Removing this metadata requires a separately reviewed migration.");
    }
}
