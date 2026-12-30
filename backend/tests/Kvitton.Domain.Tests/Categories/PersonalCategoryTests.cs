using Kvitton.Domain.Categories;

namespace Kvitton.Domain.Tests.Categories;

public class PersonalCategoryTests
{
    private static readonly Guid Owner = Guid.Parse("b0b0b0b0-0000-4000-8000-000000000001");

    [Fact]
    public void A_personal_category_belongs_to_its_user_and_is_active_and_not_system()
    {
        var category = Category.CreatePersonal(
            CategoryId.New(), Owner, "Fika på jobbet", "Coffee at work", "coffee", "#64748b");

        Assert.False(category.IsSystem);
        Assert.True(category.IsActive);
        Assert.Equal(Owner, category.UserId);
        Assert.Null(category.ParentCategoryId);
        Assert.Equal(Category.PersonalSortOrder, category.SortOrder);
    }

    [Fact]
    public void Its_key_is_derived_from_the_id_and_fits_the_column()
    {
        var id = CategoryId.New();

        var category = Category.CreatePersonal(
            id, Owner, "Fika", "Coffee", "coffee", "#64748b");

        Assert.StartsWith("custom-", category.Key);
        Assert.True(category.Key.Length <= Category.KeyMaxLength);
        Assert.Equal(category.Key, Category.CreatePersonal(id, Owner, "X", "Y", "z", "#000000").Key);
    }

    [Fact]
    public void A_personal_category_needs_a_real_user()
    {
        Assert.Throws<ArgumentException>(() => Category.CreatePersonal(
            CategoryId.New(), Guid.Empty, "Fika", "Coffee", "coffee", "#64748b"));
    }

    [Theory]
    [InlineData("", "Coffee", "coffee", "#64748b")]
    [InlineData("Fika", "", "coffee", "#64748b")]
    [InlineData("Fika", "Coffee", "", "#64748b")]
    [InlineData("Fika", "Coffee", "coffee", "teal")]
    public void The_same_field_rules_as_a_system_category_apply(
        string nameSv,
        string nameEn,
        string iconName,
        string colorHex)
    {
        Assert.Throws<ArgumentException>(() => Category.CreatePersonal(
            CategoryId.New(), Owner, nameSv, nameEn, iconName, colorHex));
    }

    [Fact]
    public void Editing_applies_the_name_the_icon_the_colour_and_the_active_flag()
    {
        var category = Category.CreatePersonal(
            CategoryId.New(), Owner, "Fika", "Coffee", "coffee", "#64748b");

        category.Edit("Fika på jobbet", "Coffee at work", "cup", "#0d9488", isActive: false);

        Assert.Equal("Fika på jobbet", category.NameSv);
        Assert.Equal("Coffee at work", category.NameEn);
        Assert.Equal("cup", category.IconName);
        Assert.Equal("#0d9488", category.ColorHex);
        Assert.False(category.IsActive);
    }

    [Fact]
    public void Editing_a_system_category_is_refused()
    {
        var system = Category.CreateSystem(
            CategoryId.New(), "livsmedel", "Livsmedel", "Groceries", "cart", "#0d9488", 1);

        Assert.Throws<InvalidOperationException>(
            () => system.Edit("Mat", "Food", "cart", "#0d9488", isActive: true));
    }

    [Fact]
    public void Editing_with_a_malformed_field_is_refused()
    {
        var category = Category.CreatePersonal(
            CategoryId.New(), Owner, "Fika", "Coffee", "coffee", "#64748b");

        Assert.Throws<ArgumentException>(
            () => category.Edit("Fika", "Coffee", "coffee", "not-a-colour", isActive: true));
    }
}
