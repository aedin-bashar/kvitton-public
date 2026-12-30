using Kvitton.Domain.Categories;

namespace Kvitton.Domain.Tests.Categories;

public class SystemCategoryEditTests
{
    [Fact]
    public void Editing_applies_the_name_the_icon_the_colour_and_the_active_flag()
    {
        var category = Category.CreateSystem(
            CategoryId.New(), "livsmedel", "Livsmedel", "Groceries", "cart", "#0d9488", 1);

        category.EditSystem("Mat & Livsmedel", "Food & Groceries", "cart-2", "#16a34a", isActive: false);

        Assert.Equal("Mat & Livsmedel", category.NameSv);
        Assert.Equal("Food & Groceries", category.NameEn);
        Assert.Equal("cart-2", category.IconName);
        Assert.Equal("#16a34a", category.ColorHex);
        Assert.False(category.IsActive);
    }

    [Fact]
    public void Editing_leaves_the_key_and_the_sort_order_untouched()
    {
        var category = Category.CreateSystem(
            CategoryId.New(), "livsmedel", "Livsmedel", "Groceries", "cart", "#0d9488", 1);

        category.EditSystem("Mat", "Food", "cart-2", "#16a34a", isActive: true);

        Assert.Equal("livsmedel", category.Key);
        Assert.Equal(1, category.SortOrder);
    }

    [Fact]
    public void Editing_a_personal_category_this_way_is_refused()
    {
        var personal = Category.CreatePersonal(
            CategoryId.New(), Guid.NewGuid(), "Fika", "Coffee", "coffee", "#64748b");

        Assert.Throws<InvalidOperationException>(
            () => personal.EditSystem("Mat", "Food", "cart", "#0d9488", isActive: true));
    }

    [Fact]
    public void Editing_with_a_malformed_field_is_refused()
    {
        var category = Category.CreateSystem(
            CategoryId.New(), "livsmedel", "Livsmedel", "Groceries", "cart", "#0d9488", 1);

        Assert.Throws<ArgumentException>(
            () => category.EditSystem("Mat", "Food", "cart", "not-a-colour", isActive: true));
    }
}
