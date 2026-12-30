using Kvitton.Domain.Categories;

namespace Kvitton.Domain.Tests.Categories;

public class CategoryTests
{
    private static readonly CategoryId Livsmedel = new(Guid.NewGuid());

    [Fact]
    public void A_system_category_carries_everything_it_was_given()
    {
        var category = Category.CreateSystem(
            Livsmedel, "livsmedel", "Livsmedel", "Groceries", "shopping-cart", "#0d9488", 1);

        Assert.Equal(Livsmedel, category.Id);
        Assert.Equal("livsmedel", category.Key);
        Assert.Equal("Livsmedel", category.NameSv);
        Assert.Equal("Groceries", category.NameEn);
        Assert.Equal("shopping-cart", category.IconName);
        Assert.Equal("#0d9488", category.ColorHex);
        Assert.Equal(1, category.SortOrder);
    }

    [Fact]
    public void A_system_category_is_active_system_and_belongs_to_nobody()
    {
        var category = Category.CreateSystem(
            Livsmedel, "livsmedel", "Livsmedel", "Groceries", "shopping-cart", "#0d9488", 1);

        Assert.True(category.IsSystem);
        Assert.True(category.IsActive);
        Assert.Null(category.UserId);
    }

    [Fact]
    public void A_system_category_has_no_parent()
    {
        var category = Category.CreateSystem(
            Livsmedel, "livsmedel", "Livsmedel", "Groceries", "shopping-cart", "#0d9488", 1);

        Assert.Null(category.ParentCategoryId);
    }

    [Fact]
    public void The_id_given_is_the_id_kept()
    {
        var id = new CategoryId(Guid.NewGuid());

        var category = Category.CreateSystem(
            id, "drivmedel", "Drivmedel", "Fuel", "fuel", "#f59e0b", 3);

        Assert.Equal(id, category.Id);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void A_key_is_required(string? key)
    {
        Assert.Throws<ArgumentException>(() => Category.CreateSystem(
            Livsmedel, key!, "Livsmedel", "Groceries", "shopping-cart", "#0d9488", 1));
    }

    [Fact]
    public void A_key_longer_than_the_column_is_refused()
    {
        var tooLong = new string('a', Category.KeyMaxLength + 1);

        Assert.Throws<ArgumentException>(() => Category.CreateSystem(
            Livsmedel, tooLong, "Livsmedel", "Groceries", "shopping-cart", "#0d9488", 1));
    }

    [Fact]
    public void A_key_exactly_as_long_as_the_column_is_kept()
    {
        var exact = new string('a', Category.KeyMaxLength);

        var category = Category.CreateSystem(
            Livsmedel, exact, "Livsmedel", "Groceries", "shopping-cart", "#0d9488", 1);

        Assert.Equal(exact, category.Key);
    }

    [Fact]
    public void A_key_is_trimmed()
    {
        var category = Category.CreateSystem(
            Livsmedel, "  livsmedel  ", "Livsmedel", "Groceries", "shopping-cart", "#0d9488", 1);

        Assert.Equal("livsmedel", category.Key);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void A_swedish_name_is_required(string? name)
    {
        Assert.Throws<ArgumentException>(() => Category.CreateSystem(
            Livsmedel, "livsmedel", name!, "Groceries", "shopping-cart", "#0d9488", 1));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void An_english_name_is_required(string? name)
    {
        Assert.Throws<ArgumentException>(() => Category.CreateSystem(
            Livsmedel, "livsmedel", "Livsmedel", name!, "shopping-cart", "#0d9488", 1));
    }

    [Fact]
    public void A_name_longer_than_the_column_is_refused()
    {
        var tooLong = new string('a', Category.NameMaxLength + 1);

        Assert.Throws<ArgumentException>(() => Category.CreateSystem(
            Livsmedel, "livsmedel", tooLong, "Groceries", "shopping-cart", "#0d9488", 1));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void An_icon_name_is_required(string? iconName)
    {
        Assert.Throws<ArgumentException>(() => Category.CreateSystem(
            Livsmedel, "livsmedel", "Livsmedel", "Groceries", iconName!, "#0d9488", 1));
    }

    [Fact]
    public void An_icon_name_longer_than_the_column_is_refused()
    {
        var tooLong = new string('a', Category.IconNameMaxLength + 1);

        Assert.Throws<ArgumentException>(() => Category.CreateSystem(
            Livsmedel, "livsmedel", "Livsmedel", "Groceries", tooLong, "#0d9488", 1));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("0d9488")]
    [InlineData("#0d948")]
    [InlineData("#0d94888")]
    [InlineData("#gggggg")]
    [InlineData("rgb(1,2,3)")]
    public void A_colour_must_be_a_hash_and_six_hex_digits(string? colorHex)
    {
        Assert.Throws<ArgumentException>(() => Category.CreateSystem(
            Livsmedel, "livsmedel", "Livsmedel", "Groceries", "shopping-cart", colorHex!, 1));
    }

    [Theory]
    [InlineData("#0d9488")]
    [InlineData("#FFFFFF")]
    [InlineData("#000000")]
    public void A_well_formed_colour_is_kept_exactly(string colorHex)
    {
        var category = Category.CreateSystem(
            Livsmedel, "livsmedel", "Livsmedel", "Groceries", "shopping-cart", colorHex, 1);

        Assert.Equal(colorHex, category.ColorHex);
    }
}
