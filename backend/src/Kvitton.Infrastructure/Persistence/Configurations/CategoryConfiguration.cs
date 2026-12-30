using Kvitton.Domain.Categories;
using Kvitton.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Kvitton.Infrastructure.Persistence.Configurations;

public sealed class CategoryConfiguration : IEntityTypeConfiguration<Category>
{
    public void Configure(EntityTypeBuilder<Category> builder)
    {
        builder.ToTable("Categories");

        builder.HasKey(c => c.Id);

        builder.Property(c => c.Id).ValueGeneratedNever();

        builder.Property(c => c.Key)
            .HasMaxLength(Category.KeyMaxLength)
            .IsRequired();

        builder.Property(c => c.NameSv)
            .HasMaxLength(Category.NameMaxLength)
            .IsRequired();

        builder.Property(c => c.NameEn)
            .HasMaxLength(Category.NameMaxLength)
            .IsRequired();

        builder.Property(c => c.IconName)
            .HasMaxLength(Category.IconNameMaxLength)
            .IsRequired();

        builder.Property(c => c.ColorHex)
            .HasColumnType("char(7)")
            .IsRequired();

        builder.Property(c => c.IsSystem).IsRequired();
        builder.Property(c => c.SortOrder).IsRequired();
        builder.Property(c => c.IsActive).IsRequired();

        builder.HasOne<Category>()
            .WithMany()
            .HasForeignKey(c => c.ParentCategoryId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(c => c.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasData(SeedSystemCategories());
    }

    private static IEnumerable<Category> SeedSystemCategories() =>
    [
        Category.CreateSystem(
            new CategoryId(SystemCategoryIds.Livsmedel),
            "livsmedel", "Livsmedel", "Groceries", "shopping-cart", "#0d9488", 1),
        Category.CreateSystem(
            new CategoryId(SystemCategoryIds.RestaurangCafe),
            "restaurang-cafe", "Restaurang & Café", "Restaurants & Cafés", "utensils", "#6366f1", 2),
        Category.CreateSystem(
            new CategoryId(SystemCategoryIds.Drivmedel),
            "drivmedel", "Drivmedel", "Fuel", "fuel", "#f59e0b", 3),
        Category.CreateSystem(
            new CategoryId(SystemCategoryIds.TransportResor),
            "transport-resor", "Transport & Resor", "Transport & Travel", "bus", "#3b82f6", 4),
        Category.CreateSystem(
            new CategoryId(SystemCategoryIds.KladerSkor),
            "klader-skor", "Kläder & Skor", "Clothing & Shoes", "shirt", "#ec4899", 5),
        Category.CreateSystem(
            new CategoryId(SystemCategoryIds.HemInredning),
            "hem-inredning", "Hem & Inredning", "Home & Interior", "home", "#8b5cf6", 6),
        Category.CreateSystem(
            new CategoryId(SystemCategoryIds.Elektronik),
            "elektronik", "Elektronik", "Electronics", "cpu", "#06b6d4", 7),
        Category.CreateSystem(
            new CategoryId(SystemCategoryIds.HalsaApotek),
            "halsa-apotek", "Hälsa & Apotek", "Health & Pharmacy", "heart-pulse", "#ef4444", 8),
        Category.CreateSystem(
            new CategoryId(SystemCategoryIds.Skonhet),
            "skonhet", "Skönhet", "Beauty", "sparkles", "#f472b6", 9),
        Category.CreateSystem(
            new CategoryId(SystemCategoryIds.FritidNoje),
            "fritid-noje", "Fritid & Nöje", "Leisure & Entertainment", "gamepad-2", "#a855f7", 10),
        Category.CreateSystem(
            new CategoryId(SystemCategoryIds.Barn),
            "barn", "Barn", "Children", "baby", "#fb923c", 11),
        Category.CreateSystem(
            new CategoryId(SystemCategoryIds.Husdjur),
            "husdjur", "Husdjur", "Pets", "paw-print", "#84cc16", 12),
        Category.CreateSystem(
            new CategoryId(SystemCategoryIds.ByggTradgard),
            "bygg-tradgard", "Bygg & Trädgård", "Building & Garden", "hammer", "#65a30d", 13),
        Category.CreateSystem(
            new CategoryId(SystemCategoryIds.Prenumerationer),
            "prenumerationer", "Prenumerationer", "Subscriptions", "refresh-cw", "#0ea5e9", 14),
        Category.CreateSystem(
            new CategoryId(SystemCategoryIds.KontorForetag),
            "kontor-foretag", "Kontor & Företag", "Office & Business", "briefcase", "#64748b", 15),
        Category.CreateSystem(
            new CategoryId(SystemCategoryIds.Ovrigt),
            "ovrigt", "Övrigt", "Other", "more-horizontal", "#94a3b8", 16),
    ];
}
