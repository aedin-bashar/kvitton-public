using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814

namespace Kvitton.Infrastructure.Persistence.Migrations;

public partial class Categories : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<Guid>(
            name: "DefaultCategoryId",
            table: "Merchants",
            type: "uniqueidentifier",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "Categories",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                ParentCategoryId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                Key = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                NameSv = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                NameEn = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                IconName = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                ColorHex = table.Column<string>(type: "char(7)", nullable: false),
                IsSystem = table.Column<bool>(type: "bit", nullable: false),
                UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                SortOrder = table.Column<int>(type: "int", nullable: false),
                IsActive = table.Column<bool>(type: "bit", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Categories", x => x.Id);
                table.ForeignKey(
                    name: "FK_Categories_Categories_ParentCategoryId",
                    column: x => x.ParentCategoryId,
                    principalTable: "Categories",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_Categories_Users_UserId",
                    column: x => x.UserId,
                    principalTable: "Users",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.InsertData(
            table: "Categories",
            columns: new[] { "Id", "ColorHex", "IconName", "IsActive", "IsSystem", "Key", "NameEn", "NameSv", "ParentCategoryId", "SortOrder", "UserId" },
            values: new object[,]
            {
                { new Guid("12682d21-8e2e-4d09-8128-66696858fc87"), "#f59e0b", "fuel", true, true, "drivmedel", "Fuel", "Drivmedel", null, 3, null },
                { new Guid("184c5d3e-4a46-4d6e-a2bf-a9fc3848cf06"), "#94a3b8", "more-horizontal", true, true, "ovrigt", "Other", "Övrigt", null, 16, null },
                { new Guid("201ce9bb-70af-49e6-b2f0-b26dcdddd746"), "#65a30d", "hammer", true, true, "bygg-tradgard", "Building & Garden", "Bygg & Trädgård", null, 13, null },
                { new Guid("22f2bb18-b5f6-450d-ba7d-99fc5b005359"), "#8b5cf6", "home", true, true, "hem-inredning", "Home & Interior", "Hem & Inredning", null, 6, null },
                { new Guid("48bb0ecd-f766-4b87-bd71-fe212e9b3d07"), "#fb923c", "baby", true, true, "barn", "Children", "Barn", null, 11, null },
                { new Guid("541fedc8-6d39-4be6-be52-185dae595919"), "#64748b", "briefcase", true, true, "kontor-foretag", "Office & Business", "Kontor & Företag", null, 15, null },
                { new Guid("79e69a51-34c5-4d30-9fef-0240a5a68501"), "#0d9488", "shopping-cart", true, true, "livsmedel", "Groceries", "Livsmedel", null, 1, null },
                { new Guid("7d52a134-ec24-4b80-9159-ef187f66dca6"), "#f472b6", "sparkles", true, true, "skonhet", "Beauty", "Skönhet", null, 9, null },
                { new Guid("84397d1f-80c4-4c35-a8eb-f74c966346f6"), "#0ea5e9", "refresh-cw", true, true, "prenumerationer", "Subscriptions", "Prenumerationer", null, 14, null },
                { new Guid("aa919759-e19f-4c9a-b18d-b2da98bf5123"), "#ec4899", "shirt", true, true, "klader-skor", "Clothing & Shoes", "Kläder & Skor", null, 5, null },
                { new Guid("cd8a7db3-0298-477f-8b8e-89fff02944f9"), "#6366f1", "utensils", true, true, "restaurang-cafe", "Restaurants & Cafés", "Restaurang & Café", null, 2, null },
                { new Guid("d6523c59-ee5f-452e-ab34-fd421002105c"), "#06b6d4", "cpu", true, true, "elektronik", "Electronics", "Elektronik", null, 7, null },
                { new Guid("e11d0746-58a6-47da-831c-d94979fd1800"), "#84cc16", "paw-print", true, true, "husdjur", "Pets", "Husdjur", null, 12, null },
                { new Guid("f2114626-abc8-45a9-914b-15f51f270e54"), "#ef4444", "heart-pulse", true, true, "halsa-apotek", "Health & Pharmacy", "Hälsa & Apotek", null, 8, null },
                { new Guid("fdc09ea6-e7ab-40c8-9af6-daa3715fff78"), "#a855f7", "gamepad-2", true, true, "fritid-noje", "Leisure & Entertainment", "Fritid & Nöje", null, 10, null },
                { new Guid("ff964e6a-d719-4d74-ae42-23dad2327bf5"), "#3b82f6", "bus", true, true, "transport-resor", "Transport & Travel", "Transport & Resor", null, 4, null }
            });

        migrationBuilder.CreateIndex(
            name: "IX_Merchants_DefaultCategoryId",
            table: "Merchants",
            column: "DefaultCategoryId");

        migrationBuilder.CreateIndex(
            name: "IX_Categories_ParentCategoryId",
            table: "Categories",
            column: "ParentCategoryId");

        migrationBuilder.CreateIndex(
            name: "IX_Categories_UserId",
            table: "Categories",
            column: "UserId");

        migrationBuilder.AddForeignKey(
            name: "FK_Merchants_Categories_DefaultCategoryId",
            table: "Merchants",
            column: "DefaultCategoryId",
            principalTable: "Categories",
            principalColumn: "Id",
            onDelete: ReferentialAction.Restrict);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "FK_Merchants_Categories_DefaultCategoryId",
            table: "Merchants");

        migrationBuilder.DropTable(
            name: "Categories");

        migrationBuilder.DropIndex(
            name: "IX_Merchants_DefaultCategoryId",
            table: "Merchants");

        migrationBuilder.DropColumn(
            name: "DefaultCategoryId",
            table: "Merchants");
    }
}
