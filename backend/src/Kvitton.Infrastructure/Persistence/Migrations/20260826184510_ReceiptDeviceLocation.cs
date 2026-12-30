using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Kvitton.Infrastructure.Persistence.Migrations;

public partial class ReceiptDeviceLocation : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<decimal>(
            name: "Latitude",
            table: "Receipts",
            type: "decimal(9,6)",
            nullable: true);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "LocationCapturedAtUtc",
            table: "Receipts",
            type: "datetimeoffset",
            nullable: true);

        migrationBuilder.AddColumn<byte>(
            name: "LocationSource",
            table: "Receipts",
            type: "tinyint",
            nullable: true);

        migrationBuilder.AddColumn<decimal>(
            name: "Longitude",
            table: "Receipts",
            type: "decimal(9,6)",
            nullable: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "Latitude",
            table: "Receipts");

        migrationBuilder.DropColumn(
            name: "LocationCapturedAtUtc",
            table: "Receipts");

        migrationBuilder.DropColumn(
            name: "LocationSource",
            table: "Receipts");

        migrationBuilder.DropColumn(
            name: "Longitude",
            table: "Receipts");
    }
}
