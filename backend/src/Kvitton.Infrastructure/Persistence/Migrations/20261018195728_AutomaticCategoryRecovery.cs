using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814

namespace Kvitton.Infrastructure.Persistence.Migrations;

public partial class AutomaticCategoryRecovery : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "CategoryClassificationRevision",
            table: "Receipts",
            type: "int",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<bool>(
            name: "CategoryProtectedByUser",
            table: "Receipts",
            type: "bit",
            nullable: false,
            defaultValue: false);

        migrationBuilder.Sql("""
                UPDATE r SET [CategoryProtectedByUser] = 1
                FROM [Receipts] r
                WHERE r.[CategoryId] IS NOT NULL AND (
                    r.[ConfirmedAtUtc] IS NOT NULL OR r.[AnalyzedAtUtc] IS NULL
                    OR r.[UpdatedAtUtc] <> r.[AnalyzedAtUtc]
                    OR EXISTS (SELECT 1 FROM [Categories] c
                        WHERE c.[Id] = r.[CategoryId] AND c.[UserId] = r.[UserId]));
                """);

        migrationBuilder.InsertData(
            table: "CategoryRules",
            columns: new[] { "Id", "CategoryId", "CreatedAtUtc", "MatchType", "Pattern", "Priority", "Scope", "TimesApplied", "UserId" },
            values: new object[,]
            {
                    { new Guid("f1700000-0000-4000-8000-000000000001"), new Guid("aa919759-e19f-4c9a-b18d-b2da98bf5123"), new DateTimeOffset(new DateTime(2026, 8, 25, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), (byte)1, "stadium", 31, (byte)0, 0, null },
                    { new Guid("f1700000-0000-4000-8000-000000000002"), new Guid("aa919759-e19f-4c9a-b18d-b2da98bf5123"), new DateTimeOffset(new DateTime(2026, 8, 25, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), (byte)1, "dressmann", 32, (byte)0, 0, null },
                    { new Guid("f1700000-0000-4000-8000-000000000003"), new Guid("79e69a51-34c5-4d30-9fef-0240a5a68501"), new DateTimeOffset(new DateTime(2026, 8, 25, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), (byte)1, "orient food", 33, (byte)0, 0, null },
                    { new Guid("f1700000-0000-4000-8000-000000000004"), new Guid("79e69a51-34c5-4d30-9fef-0240a5a68501"), new DateTimeOffset(new DateTime(2026, 8, 25, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), (byte)1, "willy s", 34, (byte)0, 0, null },
                    { new Guid("f1700000-0000-4000-8100-000000000001"), new Guid("79e69a51-34c5-4d30-9fef-0240a5a68501"), new DateTimeOffset(new DateTime(2026, 8, 25, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), (byte)2, "potatis", 100, (byte)0, 0, null },
                    { new Guid("f1700000-0000-4000-8100-000000000002"), new Guid("79e69a51-34c5-4d30-9fef-0240a5a68501"), new DateTimeOffset(new DateTime(2026, 8, 25, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), (byte)2, "päron", 101, (byte)0, 0, null },
                    { new Guid("f1700000-0000-4000-8100-000000000003"), new Guid("79e69a51-34c5-4d30-9fef-0240a5a68501"), new DateTimeOffset(new DateTime(2026, 8, 25, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), (byte)2, "persika", 102, (byte)0, 0, null },
                    { new Guid("f1700000-0000-4000-8100-000000000004"), new Guid("79e69a51-34c5-4d30-9fef-0240a5a68501"), new DateTimeOffset(new DateTime(2026, 8, 25, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), (byte)2, "nektarin", 103, (byte)0, 0, null },
                    { new Guid("f1700000-0000-4000-8100-000000000005"), new Guid("79e69a51-34c5-4d30-9fef-0240a5a68501"), new DateTimeOffset(new DateTime(2026, 8, 25, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), (byte)2, "plommon", 104, (byte)0, 0, null },
                    { new Guid("f1700000-0000-4000-8100-000000000006"), new Guid("79e69a51-34c5-4d30-9fef-0240a5a68501"), new DateTimeOffset(new DateTime(2026, 8, 25, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), (byte)2, "bananer", 105, (byte)0, 0, null },
                    { new Guid("f1700000-0000-4000-8100-000000000007"), new Guid("79e69a51-34c5-4d30-9fef-0240a5a68501"), new DateTimeOffset(new DateTime(2026, 8, 25, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), (byte)2, "vitkål", 106, (byte)0, 0, null },
                    { new Guid("f1700000-0000-4000-8100-000000000008"), new Guid("79e69a51-34c5-4d30-9fef-0240a5a68501"), new DateTimeOffset(new DateTime(2026, 8, 25, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), (byte)2, "mandel naturell", 107, (byte)0, 0, null },
                    { new Guid("f1700000-0000-4000-8100-000000000009"), new Guid("79e69a51-34c5-4d30-9fef-0240a5a68501"), new DateTimeOffset(new DateTime(2026, 8, 25, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), (byte)2, "cashew naturell", 108, (byte)0, 0, null },
                    { new Guid("f1700000-0000-4000-8100-000000000010"), new Guid("79e69a51-34c5-4d30-9fef-0240a5a68501"), new DateTimeOffset(new DateTime(2026, 8, 25, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), (byte)2, "snabbkaffe", 109, (byte)0, 0, null },
                    { new Guid("f1700000-0000-4000-8100-000000000011"), new Guid("79e69a51-34c5-4d30-9fef-0240a5a68501"), new DateTimeOffset(new DateTime(2026, 8, 25, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), (byte)2, "tunnbröd", 110, (byte)0, 0, null },
                    { new Guid("f1700000-0000-4000-8100-000000000012"), new Guid("79e69a51-34c5-4d30-9fef-0240a5a68501"), new DateTimeOffset(new DateTime(2026, 8, 25, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), (byte)2, "godmorgon apelsin", 111, (byte)0, 0, null },
                    { new Guid("f1700000-0000-4000-8100-000000000013"), new Guid("22f2bb18-b5f6-450d-ba7d-99fc5b005359"), new DateTimeOffset(new DateTime(2026, 8, 25, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), (byte)2, "avfallspåsar", 112, (byte)0, 0, null },
                    { new Guid("f1700000-0000-4000-8100-000000000014"), new Guid("22f2bb18-b5f6-450d-ba7d-99fc5b005359"), new DateTimeOffset(new DateTime(2026, 8, 25, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), (byte)2, "effekt klor", 113, (byte)0, 0, null },
                    { new Guid("f1700000-0000-4000-8100-000000000015"), new Guid("22f2bb18-b5f6-450d-ba7d-99fc5b005359"), new DateTimeOffset(new DateTime(2026, 8, 25, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), (byte)2, "kulörtvätt", 114, (byte)0, 0, null },
                    { new Guid("f1700000-0000-4000-8100-000000000016"), new Guid("aa919759-e19f-4c9a-b18d-b2da98bf5123"), new DateTimeOffset(new DateTime(2026, 8, 25, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), (byte)2, "puma shuffle", 115, (byte)0, 0, null },
                    { new Guid("f1700000-0000-4000-8100-000000000017"), new Guid("aa919759-e19f-4c9a-b18d-b2da98bf5123"), new DateTimeOffset(new DateTime(2026, 8, 25, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), (byte)2, "frank dandy", 116, (byte)0, 0, null }
            });

        migrationBuilder.CreateIndex(
            name: "IX_Receipts_CategoryClassificationRevision_CategoryProtectedByUser_UserId",
            table: "Receipts",
            columns: new[] { "CategoryClassificationRevision", "CategoryProtectedByUser", "UserId" });
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        throw new NotSupportedException(
            "Roll back the application while retaining category protection and repair metadata. "
            + "Removing them requires a separately reviewed migration.");
    }
}
