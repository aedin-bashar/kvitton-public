using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Kvitton.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class ExplicitReturnWindow : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "ReturnWindowDays",
            table: "Receipts",
            type: "int",
            nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        throw new System.NotSupportedException("Keep the nullable column when rolling back the application to preserve extracted return terms.");
    }
}
