using Kvitton.Domain.Categories;
using Kvitton.Infrastructure.Persistence;
using Kvitton.Infrastructure.Persistence.Converters;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Kvitton.Infrastructure.Tests.Persistence;

public class CategoryModelTests
{
    private static readonly string[] ExpectedKeys =
    [
        "livsmedel", "restaurang-cafe", "drivmedel", "transport-resor", "klader-skor",
        "hem-inredning", "elektronik", "halsa-apotek", "skonhet", "fritid-noje", "barn",
        "husdjur", "bygg-tradgard", "prenumerationer", "kontor-foretag", "ovrigt",
    ];

    private static KvittonDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<KvittonDbContext>()
            .UseSqlServer()
            .Options;

        return new KvittonDbContext(options);
    }

    private static IEntityType Categories()
    {
        using var context = CreateContext();

        return context.Model.FindEntityType(typeof(Category))!;
    }

    private static IEntityType CategoriesForSeedData()
    {
        using var context = CreateContext();

        return context.GetService<IDesignTimeModel>().Model.FindEntityType(typeof(Category))!;
    }

    [Fact]
    public void The_category_tree_is_mapped_under_the_name_the_spec_lists()
    {
        Assert.Equal("Categories", Categories().GetTableName());
    }

    [Fact]
    public void A_category_id_is_a_uniqueidentifier_never_generated_by_the_database()
    {
        var id = Categories().FindProperty(nameof(Category.Id))!;

        Assert.Equal(ValueGenerated.Never, id.ValueGenerated);
        Assert.IsType<CategoryIdConverter>(id.GetValueConverter());
        Assert.Equal("uniqueidentifier", id.GetColumnType());
    }

    [Fact]
    public void The_key_and_names_are_required_and_bounded_as_the_spec_bounds_them()
    {
        var key = Categories().FindProperty(nameof(Category.Key))!;
        var nameSv = Categories().FindProperty(nameof(Category.NameSv))!;
        var nameEn = Categories().FindProperty(nameof(Category.NameEn))!;

        Assert.False(key.IsNullable);
        Assert.Equal(Category.KeyMaxLength, key.GetMaxLength());

        Assert.False(nameSv.IsNullable);
        Assert.Equal(Category.NameMaxLength, nameSv.GetMaxLength());

        Assert.False(nameEn.IsNullable);
        Assert.Equal(Category.NameMaxLength, nameEn.GetMaxLength());
    }

    [Fact]
    public void The_icon_is_required_and_bounded()
    {
        var iconName = Categories().FindProperty(nameof(Category.IconName))!;

        Assert.False(iconName.IsNullable);
        Assert.Equal(Category.IconNameMaxLength, iconName.GetMaxLength());
    }

    [Fact]
    public void The_colour_is_a_fixed_width_hex_string()
    {
        var colorHex = Categories().FindProperty(nameof(Category.ColorHex))!;

        Assert.False(colorHex.IsNullable);
        Assert.Equal("char(7)", colorHex.GetColumnType());
    }

    [Fact]
    public void Is_system_sort_order_and_is_active_are_all_required()
    {
        Assert.False(Categories().FindProperty(nameof(Category.IsSystem))!.IsNullable);
        Assert.False(Categories().FindProperty(nameof(Category.SortOrder))!.IsNullable);
        Assert.False(Categories().FindProperty(nameof(Category.IsActive))!.IsNullable);
    }

    [Fact]
    public void A_category_may_nest_under_another_but_deleting_one_is_restricted()
    {
        using var context = CreateContext();

        var foreignKey = Assert.Single(
            Categories().GetForeignKeys(),
            candidate => candidate.PrincipalEntityType.ClrType == typeof(Category));

        Assert.True(foreignKey.Properties.Single().IsNullable);
        Assert.Equal(DeleteBehavior.Restrict, foreignKey.DeleteBehavior);
        Assert.Empty(foreignKey.PrincipalEntityType.GetNavigations());
    }

    [Fact]
    public void A_categorys_owner_is_cascaded_from_the_account()
    {
        var userId = Categories().FindProperty(nameof(Category.UserId))!;

        Assert.True(userId.IsNullable);

        var foreignKey = Assert.Single(
            Categories().GetForeignKeys(),
            candidate => candidate.PrincipalEntityType.ClrType != typeof(Category));

        Assert.Equal(DeleteBehavior.Cascade, foreignKey.DeleteBehavior);
    }

    [Fact]
    public void Exactly_sixteen_system_categories_are_seeded()
    {
        Assert.Equal(16, CategoriesForSeedData().GetSeedData().Count());
    }

    [Fact]
    public void Every_seeded_key_from_the_spec_is_present_and_none_repeats()
    {
        var keys = CategoriesForSeedData().GetSeedData()
            .Select(row => (string)row[nameof(Category.Key)]!)
            .ToArray();

        Assert.Equal(ExpectedKeys.Length, keys.Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(ExpectedKeys.OrderBy(k => k, StringComparer.Ordinal), keys.OrderBy(k => k, StringComparer.Ordinal));
    }

    [Fact]
    public void Every_seeded_category_is_an_active_system_category_with_no_owner_and_no_parent()
    {
        foreach (var row in CategoriesForSeedData().GetSeedData())
        {
            Assert.True((bool)row[nameof(Category.IsSystem)]!);
            Assert.True((bool)row[nameof(Category.IsActive)]!);
            Assert.Null(row[nameof(Category.UserId)]);
            Assert.Null(row[nameof(Category.ParentCategoryId)]);
        }
    }

    [Fact]
    public void Every_seeded_category_has_a_distinct_fixed_id()
    {
        var ids = CategoriesForSeedData().GetSeedData()
            .Select(row => ((CategoryId)row[nameof(Category.Id)]!).Value)
            .ToArray();

        Assert.Equal(16, ids.Distinct().Count());
        Assert.DoesNotContain(Guid.Empty, ids);
    }

    [Fact]
    public void Livsmedel_is_seeded_first_and_carries_the_colour_the_mockup_shows()
    {
        var livsmedel = CategoriesForSeedData().GetSeedData()
            .Single(row => (string)row[nameof(Category.Key)]! == "livsmedel");

        Assert.Equal(1, (int)livsmedel[nameof(Category.SortOrder)]!);
        Assert.Equal("Livsmedel", livsmedel[nameof(Category.NameSv)]);
        Assert.Equal("#0d9488", livsmedel[nameof(Category.ColorHex)]);
    }
}
