using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Kvitton.Infrastructure.Persistence.Migrations;

public partial class ReceiptProcessingAttempts : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "ReceiptProcessingAttempts",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                ReceiptId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                AttemptNumber = table.Column<int>(type: "int", nullable: false),
                StartedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                FinishedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                Outcome = table.Column<byte>(type: "tinyint", nullable: false),
                ProviderOperationId = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                ErrorCode = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                ErrorDetail = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                QuotaReservationId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                DurationMs = table.Column<int>(type: "int", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ReceiptProcessingAttempts", x => x.Id);
                table.ForeignKey(
                    name: "FK_ReceiptProcessingAttempts_Receipts_ReceiptId",
                    column: x => x.ReceiptId,
                    principalTable: "Receipts",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_ReceiptProcessingAttempts_ReceiptId_AttemptNumber",
            table: "ReceiptProcessingAttempts",
            columns: new[] { "ReceiptId", "AttemptNumber" });

        migrationBuilder.CreateIndex(
            name: "IX_ReceiptProcessingAttempts_StartedAtUtc",
            table: "ReceiptProcessingAttempts",
            column: "StartedAtUtc");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "ReceiptProcessingAttempts");
    }
}
