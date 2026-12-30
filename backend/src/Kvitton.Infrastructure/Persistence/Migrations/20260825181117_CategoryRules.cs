using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814

namespace Kvitton.Infrastructure.Persistence.Migrations;

public partial class CategoryRules : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "CategoryRules",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Scope = table.Column<byte>(type: "tinyint", nullable: false),
                UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                CategoryId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                MatchType = table.Column<byte>(type: "tinyint", nullable: false),
                Pattern = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                Priority = table.Column<int>(type: "int", nullable: false),
                CreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                TimesApplied = table.Column<int>(type: "int", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_CategoryRules", x => x.Id);
                table.ForeignKey(
                    name: "FK_CategoryRules_Categories_CategoryId",
                    column: x => x.CategoryId,
                    principalTable: "Categories",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_CategoryRules_Users_UserId",
                    column: x => x.UserId,
                    principalTable: "Users",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.InsertData(
            table: "CategoryRules",
            columns: new[] { "Id", "CategoryId", "CreatedAtUtc", "MatchType", "Pattern", "Priority", "Scope", "TimesApplied", "UserId" },
            values: new object[,]
            {
                { new Guid("0a4186d9-bdcf-44b6-b024-d87a4a89384f"), new Guid("aa919759-e19f-4c9a-b18d-b2da98bf5123"), new DateTimeOffset(new DateTime(2026, 8, 25, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), (byte)1, "h m", 16, (byte)0, 0, null },
                { new Guid("0ae687a9-51fc-4814-aae6-cb59049b907a"), new Guid("d6523c59-ee5f-452e-ab34-fd421002105c"), new DateTimeOffset(new DateTime(2026, 8, 25, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), (byte)1, "netonnet", 21, (byte)0, 0, null },
                { new Guid("37acb6e3-d117-4539-a7c9-47126f3ef7d2"), new Guid("201ce9bb-70af-49e6-b2f0-b26dcdddd746"), new DateTimeOffset(new DateTime(2026, 8, 25, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), (byte)1, "clas ohlson", 23, (byte)0, 0, null },
                { new Guid("44eb1556-3272-4f82-836f-2ab720d5f9c0"), new Guid("f2114626-abc8-45a9-914b-15f51f270e54"), new DateTimeOffset(new DateTime(2026, 8, 25, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), (byte)1, "apotek hjärtat", 13, (byte)0, 0, null },
                { new Guid("4705d76c-79a1-40c9-935f-46b47f89233e"), new Guid("12682d21-8e2e-4d09-8128-66696858fc87"), new DateTimeOffset(new DateTime(2026, 8, 25, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), (byte)1, "ingo", 12, (byte)0, 0, null },
                { new Guid("47406aac-8ffb-4680-9ccd-acb802b9f845"), new Guid("79e69a51-34c5-4d30-9fef-0240a5a68501"), new DateTimeOffset(new DateTime(2026, 8, 25, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), (byte)1, "systembolaget", 7, (byte)0, 0, null },
                { new Guid("4a5da718-f4b8-427f-b417-2d0672981bd6"), new Guid("ff964e6a-d719-4d74-ae42-23dad2327bf5"), new DateTimeOffset(new DateTime(2026, 8, 25, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), (byte)1, "västtrafik", 29, (byte)0, 0, null },
                { new Guid("6105427d-90c3-4ec2-b97f-d6d517b9dec7"), new Guid("201ce9bb-70af-49e6-b2f0-b26dcdddd746"), new DateTimeOffset(new DateTime(2026, 8, 25, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), (byte)1, "jula", 24, (byte)0, 0, null },
                { new Guid("63b5709e-2bcc-47c6-b026-339d5ac83de0"), new Guid("79e69a51-34c5-4d30-9fef-0240a5a68501"), new DateTimeOffset(new DateTime(2026, 8, 25, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), (byte)1, "lidl", 5, (byte)0, 0, null },
                { new Guid("72516b71-6e20-40d3-9b2e-e7c91a45410e"), new Guid("aa919759-e19f-4c9a-b18d-b2da98bf5123"), new DateTimeOffset(new DateTime(2026, 8, 25, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), (byte)1, "lindex", 17, (byte)0, 0, null },
                { new Guid("75ca1582-084d-47ac-a9cc-1d9a4eddfbc5"), new Guid("d6523c59-ee5f-452e-ab34-fd421002105c"), new DateTimeOffset(new DateTime(2026, 8, 25, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), (byte)1, "elgiganten", 19, (byte)0, 0, null },
                { new Guid("7780a5ca-27c6-471c-9d83-fad42da26c5f"), new Guid("79e69a51-34c5-4d30-9fef-0240a5a68501"), new DateTimeOffset(new DateTime(2026, 8, 25, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), (byte)1, "hemköp", 4, (byte)0, 0, null },
                { new Guid("80e34f31-ed5d-4e5b-b523-d2696a34639d"), new Guid("d6523c59-ee5f-452e-ab34-fd421002105c"), new DateTimeOffset(new DateTime(2026, 8, 25, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), (byte)1, "power", 20, (byte)0, 0, null },
                { new Guid("88a44118-f8dc-4f7a-87f6-9d90f26ce60f"), new Guid("22f2bb18-b5f6-450d-ba7d-99fc5b005359"), new DateTimeOffset(new DateTime(2026, 8, 25, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), (byte)1, "ikea", 27, (byte)0, 0, null },
                { new Guid("8a6af8bc-069b-4434-ae40-7494a8a4f8af"), new Guid("201ce9bb-70af-49e6-b2f0-b26dcdddd746"), new DateTimeOffset(new DateTime(2026, 8, 25, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), (byte)1, "bauhaus", 26, (byte)0, 0, null },
                { new Guid("9247c542-6389-48e9-b4ae-0aacfd1587ea"), new Guid("201ce9bb-70af-49e6-b2f0-b26dcdddd746"), new DateTimeOffset(new DateTime(2026, 8, 25, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), (byte)1, "byggmax", 25, (byte)0, 0, null },
                { new Guid("99f93ad4-0489-4a2f-a01b-220ee7622f8b"), new Guid("12682d21-8e2e-4d09-8128-66696858fc87"), new DateTimeOffset(new DateTime(2026, 8, 25, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), (byte)1, "st1", 11, (byte)0, 0, null },
                { new Guid("a50c9ac9-e592-4ab8-b6aa-2b1da2d62294"), new Guid("79e69a51-34c5-4d30-9fef-0240a5a68501"), new DateTimeOffset(new DateTime(2026, 8, 25, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), (byte)1, "willys", 3, (byte)0, 0, null },
                { new Guid("afce916b-17b7-4a29-ac13-f7cb6e5d0258"), new Guid("aa919759-e19f-4c9a-b18d-b2da98bf5123"), new DateTimeOffset(new DateTime(2026, 8, 25, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), (byte)1, "kappahl", 18, (byte)0, 0, null },
                { new Guid("b5000979-8a72-40ff-94c9-19fba909af19"), new Guid("12682d21-8e2e-4d09-8128-66696858fc87"), new DateTimeOffset(new DateTime(2026, 8, 25, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), (byte)1, "circle k", 8, (byte)0, 0, null },
                { new Guid("d58cfeaf-9ada-4a67-9fb3-969b9af52e39"), new Guid("f2114626-abc8-45a9-914b-15f51f270e54"), new DateTimeOffset(new DateTime(2026, 8, 25, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), (byte)1, "apoteket", 15, (byte)0, 0, null },
                { new Guid("d84e6423-1c3b-4872-81a0-90fa0ece6f99"), new Guid("12682d21-8e2e-4d09-8128-66696858fc87"), new DateTimeOffset(new DateTime(2026, 8, 25, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), (byte)1, "preem", 10, (byte)0, 0, null },
                { new Guid("dae6a01b-bf16-49f9-a3f6-44857df63b75"), new Guid("d6523c59-ee5f-452e-ab34-fd421002105c"), new DateTimeOffset(new DateTime(2026, 8, 25, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), (byte)1, "kjell company", 22, (byte)0, 0, null },
                { new Guid("e24ec537-8ca8-480a-8c88-636497be78d2"), new Guid("79e69a51-34c5-4d30-9fef-0240a5a68501"), new DateTimeOffset(new DateTime(2026, 8, 25, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), (byte)1, "ica", 1, (byte)0, 0, null },
                { new Guid("e7886b5c-fc78-4674-b8a7-d783e8a3c157"), new Guid("79e69a51-34c5-4d30-9fef-0240a5a68501"), new DateTimeOffset(new DateTime(2026, 8, 25, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), (byte)1, "coop", 2, (byte)0, 0, null },
                { new Guid("e9e6fd74-7c7c-4f7d-8910-97b461a997e8"), new Guid("ff964e6a-d719-4d74-ae42-23dad2327bf5"), new DateTimeOffset(new DateTime(2026, 8, 25, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), (byte)1, "sl", 28, (byte)0, 0, null },
                { new Guid("eb08ae9c-d2d5-4f00-aa17-f898b7d10715"), new Guid("f2114626-abc8-45a9-914b-15f51f270e54"), new DateTimeOffset(new DateTime(2026, 8, 25, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), (byte)1, "kronans apotek", 14, (byte)0, 0, null },
                { new Guid("f4c7d074-3416-4a11-9ffd-baa699b5fb40"), new Guid("ff964e6a-d719-4d74-ae42-23dad2327bf5"), new DateTimeOffset(new DateTime(2026, 8, 25, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), (byte)1, "sj", 30, (byte)0, 0, null },
                { new Guid("f8642d37-ceda-4a8f-a23f-4e461728df9d"), new Guid("12682d21-8e2e-4d09-8128-66696858fc87"), new DateTimeOffset(new DateTime(2026, 8, 25, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), (byte)1, "okq8", 9, (byte)0, 0, null },
                { new Guid("fb9bd7a8-340c-43a7-bdbe-ceb98769c459"), new Guid("79e69a51-34c5-4d30-9fef-0240a5a68501"), new DateTimeOffset(new DateTime(2026, 8, 25, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), (byte)1, "city gross", 6, (byte)0, 0, null }
            });

        migrationBuilder.CreateIndex(
            name: "IX_CategoryRules_CategoryId",
            table: "CategoryRules",
            column: "CategoryId");

        migrationBuilder.CreateIndex(
            name: "IX_CategoryRules_Scope_UserId_Priority",
            table: "CategoryRules",
            columns: new[] { "Scope", "UserId", "Priority" });

        migrationBuilder.CreateIndex(
            name: "IX_CategoryRules_UserId",
            table: "CategoryRules",
            column: "UserId");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "CategoryRules");
    }
}
