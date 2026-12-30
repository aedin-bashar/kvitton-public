using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Kvitton.Infrastructure.Persistence.Migrations;

public partial class ReceiptTables : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "Receipts",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Status = table.Column<byte>(type: "tinyint", nullable: false),
                WaitingReason = table.Column<byte>(type: "tinyint", nullable: true),
                FailureReason = table.Column<byte>(type: "tinyint", nullable: true),
                WaitingSinceUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                NextAutomaticRetryAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                LastProcessingAttemptAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                ProcessingAttemptCount = table.Column<int>(type: "int", nullable: false),
                ConfirmedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                CreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                UpdatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                DeletedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Receipts", x => x.Id);
                table.ForeignKey(
                    name: "FK_Receipts_Users_UserId",
                    column: x => x.UserId,
                    principalTable: "Users",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "ReceiptImages",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                ReceiptId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Content = table.Column<byte[]>(type: "varbinary(max)", nullable: false),
                ContentType = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                OriginalFileName = table.Column<string>(type: "nvarchar(255)", maxLength: 255, nullable: true),
                FileSizeBytes = table.Column<int>(type: "int", nullable: false),
                Width = table.Column<int>(type: "int", nullable: true),
                Height = table.Column<int>(type: "int", nullable: true),
                FileHash = table.Column<byte[]>(type: "binary(32)", nullable: false),
                ThumbnailContent = table.Column<byte[]>(type: "varbinary(max)", nullable: true),
                UploadedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ReceiptImages", x => x.Id);
                table.ForeignKey(
                    name: "FK_ReceiptImages_Receipts_ReceiptId",
                    column: x => x.ReceiptId,
                    principalTable: "Receipts",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "ReceiptItems",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                ReceiptId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Description = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                NormalisedName = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                Quantity = table.Column<decimal>(type: "decimal(18,3)", nullable: true),
                UnitPrice = table.Column<decimal>(type: "decimal(18,2)", nullable: true),
                TotalPrice = table.Column<decimal>(type: "decimal(18,2)", nullable: true),
                VatRate = table.Column<decimal>(type: "decimal(5,2)", nullable: true),
                ProductCode = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                Confidence = table.Column<decimal>(type: "decimal(5,4)", nullable: true),
                SortOrder = table.Column<int>(type: "int", nullable: false),
                WasUserCorrected = table.Column<bool>(type: "bit", nullable: false, defaultValue: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ReceiptItems", x => x.Id);
                table.ForeignKey(
                    name: "FK_ReceiptItems_Receipts_ReceiptId",
                    column: x => x.ReceiptId,
                    principalTable: "Receipts",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_ReceiptImages_FileHash",
            table: "ReceiptImages",
            column: "FileHash");

        migrationBuilder.CreateIndex(
            name: "IX_ReceiptImages_ReceiptId",
            table: "ReceiptImages",
            column: "ReceiptId",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_ReceiptItems_ReceiptId",
            table: "ReceiptItems",
            column: "ReceiptId");

        migrationBuilder.CreateIndex(
            name: "IX_Receipts_Status_WaitingSinceUtc",
            table: "Receipts",
            columns: new[] { "Status", "WaitingSinceUtc" });

        migrationBuilder.CreateIndex(
            name: "IX_Receipts_UserId_DeletedAtUtc",
            table: "Receipts",
            columns: new[] { "UserId", "DeletedAtUtc" });

        migrationBuilder.CreateIndex(
            name: "IX_Receipts_UserId_Status",
            table: "Receipts",
            columns: new[] { "UserId", "Status" });
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "ReceiptImages");

        migrationBuilder.DropTable(
            name: "ReceiptItems");

        migrationBuilder.DropTable(
            name: "Receipts");
    }
}
