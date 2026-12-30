using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Kvitton.Infrastructure.Persistence.Migrations;

public partial class AuditLogEntries : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "AuditLogEntries",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                ActorUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                ActorEmail = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false),
                Action = table.Column<string>(type: "varchar(100)", unicode: false, maxLength: 100, nullable: false),
                TargetType = table.Column<string>(type: "varchar(100)", unicode: false, maxLength: 100, nullable: false),
                TargetId = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                Detail = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: false),
                IpAddress = table.Column<string>(type: "varchar(45)", unicode: false, maxLength: 45, nullable: true),
                OccurredAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AuditLogEntries", x => x.Id);
            });

        migrationBuilder.CreateIndex(
            name: "IX_AuditLogEntries_ActorUserId_OccurredAtUtc",
            table: "AuditLogEntries",
            columns: new[] { "ActorUserId", "OccurredAtUtc" });

        migrationBuilder.CreateIndex(
            name: "IX_AuditLogEntries_OccurredAtUtc",
            table: "AuditLogEntries",
            column: "OccurredAtUtc");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "AuditLogEntries");
    }
}
