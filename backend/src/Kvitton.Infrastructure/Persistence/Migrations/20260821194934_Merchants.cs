using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Kvitton.Infrastructure.Persistence.Migrations;

public partial class Merchants : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<Guid>(
            name: "MerchantId",
            table: "Receipts",
            type: "uniqueidentifier",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "Merchants",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                CanonicalName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                NormalisedKey = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                Address = table.Column<string>(type: "nvarchar(400)", maxLength: 400, nullable: true),
                PostalCode = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                City = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: true),
                CountryCode = table.Column<string>(type: "char(2)", nullable: true),
                GeocodeStatus = table.Column<byte>(type: "tinyint", nullable: false),
                CreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                GeocodedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                Latitude = table.Column<decimal>(type: "decimal(9,6)", nullable: true),
                Longitude = table.Column<decimal>(type: "decimal(9,6)", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Merchants", x => x.Id);
            });

        migrationBuilder.CreateIndex(
            name: "IX_Receipts_MerchantId",
            table: "Receipts",
            column: "MerchantId");

        migrationBuilder.CreateIndex(
            name: "IX_Receipts_UserId_MerchantId",
            table: "Receipts",
            columns: new[] { "UserId", "MerchantId" });

        migrationBuilder.CreateIndex(
            name: "IX_Merchants_GeocodeStatus",
            table: "Merchants",
            column: "GeocodeStatus");

        migrationBuilder.CreateIndex(
            name: "IX_Merchants_NormalisedKey",
            table: "Merchants",
            column: "NormalisedKey",
            unique: true);

        migrationBuilder.AddForeignKey(
            name: "FK_Receipts_Merchants_MerchantId",
            table: "Receipts",
            column: "MerchantId",
            principalTable: "Merchants",
            principalColumn: "Id",
            onDelete: ReferentialAction.Restrict);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "FK_Receipts_Merchants_MerchantId",
            table: "Receipts");

        migrationBuilder.DropTable(
            name: "Merchants");

        migrationBuilder.DropIndex(
            name: "IX_Receipts_MerchantId",
            table: "Receipts");

        migrationBuilder.DropIndex(
            name: "IX_Receipts_UserId_MerchantId",
            table: "Receipts");

        migrationBuilder.DropColumn(
            name: "MerchantId",
            table: "Receipts");
    }
}
