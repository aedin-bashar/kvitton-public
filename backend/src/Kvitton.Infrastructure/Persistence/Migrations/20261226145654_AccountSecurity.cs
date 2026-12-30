using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Kvitton.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class AccountSecurity : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "LastAuthenticatorUseUtc",
            table: "Users",
            type: "datetimeoffset",
            nullable: true);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "PasswordChangedAtUtc",
            table: "Users",
            type: "datetimeoffset",
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "SessionKey",
            table: "RefreshTokens",
            type: "uniqueidentifier",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "SecurityEvents",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Kind = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                BrowserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                DeviceLabel = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: true),
                AtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_SecurityEvents", x => x.Id);
                table.ForeignKey(
                    name: "FK_SecurityEvents_Users_UserId",
                    column: x => x.UserId,
                    principalTable: "Users",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_RefreshTokens_UserId_SessionKey_RevokedAtUtc",
            table: "RefreshTokens",
            columns: new[] { "UserId", "SessionKey", "RevokedAtUtc" });

        migrationBuilder.CreateIndex(
            name: "IX_SecurityEvents_UserId_AtUtc",
            table: "SecurityEvents",
            columns: new[] { "UserId", "AtUtc" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        throw new System.NotSupportedException("Preserve security history and session bindings on application rollback.");
    }
}
