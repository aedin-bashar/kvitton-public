using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Kvitton.Infrastructure.Persistence.Migrations;

public partial class QuotaTables : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "AnalysisQuotaPeriods",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                PeriodKey = table.Column<string>(type: "char(7)", unicode: false, fixedLength: true, maxLength: 7, nullable: false),
                LimitPages = table.Column<int>(type: "int", nullable: false),
                ReservedPages = table.Column<int>(type: "int", nullable: false),
                CompletedPages = table.Column<int>(type: "int", nullable: false),
                ProviderReportedExhausted = table.Column<bool>(type: "bit", nullable: false),
                ProviderExhaustedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                CreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                UpdatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AnalysisQuotaPeriods", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "AnalysisQuotaReservations",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                ReceiptId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                PeriodKey = table.Column<string>(type: "char(7)", unicode: false, fixedLength: true, maxLength: 7, nullable: false),
                PageCount = table.Column<int>(type: "int", nullable: false),
                Status = table.Column<byte>(type: "tinyint", nullable: false),
                ReservedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                CompletedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AnalysisQuotaReservations", x => x.Id);
                table.ForeignKey(
                    name: "FK_AnalysisQuotaReservations_Receipts_ReceiptId",
                    column: x => x.ReceiptId,
                    principalTable: "Receipts",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_AnalysisQuotaReservations_Users_UserId",
                    column: x => x.UserId,
                    principalTable: "Users",
                    principalColumn: "Id");
            });

        migrationBuilder.CreateTable(
            name: "UserQuotaUsages",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                PeriodKey = table.Column<string>(type: "char(7)", unicode: false, fixedLength: true, maxLength: 7, nullable: false),
                PagesUsed = table.Column<int>(type: "int", nullable: false),
                PagesReserved = table.Column<int>(type: "int", nullable: false),
                CapOverride = table.Column<int>(type: "int", nullable: true),
                BonusPages = table.Column<int>(type: "int", nullable: false, defaultValue: 0),
                UpdatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_UserQuotaUsages", x => x.Id);
                table.ForeignKey(
                    name: "FK_UserQuotaUsages_Users_UserId",
                    column: x => x.UserId,
                    principalTable: "Users",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_AnalysisQuotaPeriods_PeriodKey",
            table: "AnalysisQuotaPeriods",
            column: "PeriodKey",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_AnalysisQuotaReservations_PeriodKey_Status",
            table: "AnalysisQuotaReservations",
            columns: new[] { "PeriodKey", "Status" });

        migrationBuilder.CreateIndex(
            name: "IX_AnalysisQuotaReservations_ReceiptId",
            table: "AnalysisQuotaReservations",
            column: "ReceiptId");

        migrationBuilder.CreateIndex(
            name: "IX_AnalysisQuotaReservations_UserId",
            table: "AnalysisQuotaReservations",
            column: "UserId");

        migrationBuilder.CreateIndex(
            name: "IX_UserQuotaUsages_UserId_PeriodKey",
            table: "UserQuotaUsages",
            columns: new[] { "UserId", "PeriodKey" },
            unique: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "AnalysisQuotaPeriods");

        migrationBuilder.DropTable(
            name: "AnalysisQuotaReservations");

        migrationBuilder.DropTable(
            name: "UserQuotaUsages");
    }
}
