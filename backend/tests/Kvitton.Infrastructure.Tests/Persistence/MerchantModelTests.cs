using Kvitton.Domain.Categories;
using Kvitton.Domain.Merchants;
using Kvitton.Domain.Receipts;
using Kvitton.Infrastructure.Persistence;
using Kvitton.Infrastructure.Persistence.Configurations;
using Kvitton.Infrastructure.Persistence.Converters;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Kvitton.Infrastructure.Tests.Persistence;

public class MerchantModelTests
{
    private static KvittonDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<KvittonDbContext>()
            .UseSqlServer()
            .Options;

        return new KvittonDbContext(options);
    }

    private static IEntityType Merchants()
    {
        using var context = CreateContext();

        return context.Model.FindEntityType(typeof(Merchant))!;
    }

    [Fact]
    public void The_directory_is_mapped_under_the_name_the_spec_lists()
    {
        Assert.Equal("Merchants", Merchants().GetTableName());
    }

    [Fact]
    public void A_merchant_id_is_the_one_the_domain_minted_and_a_uniqueidentifier_in_the_database()
    {
        var id = Merchants().FindProperty(nameof(Merchant.Id))!;

        Assert.Equal(ValueGenerated.Never, id.ValueGenerated);
        Assert.IsType<MerchantIdConverter>(id.GetValueConverter());
        Assert.Equal("uniqueidentifier", id.GetColumnType());
    }

    [Fact]
    public void The_name_and_its_key_are_required_and_bounded_as_the_spec_bounds_them()
    {
        var canonical = Merchants().FindProperty(nameof(Merchant.CanonicalName))!;
        var key = Merchants().FindProperty(nameof(Merchant.NormalisedKey))!;

        Assert.False(canonical.IsNullable);
        Assert.False(key.IsNullable);
        Assert.Equal(MerchantName.MaxLength, canonical.GetMaxLength());
        Assert.Equal(MerchantName.MaxLength, key.GetMaxLength());
    }

    [Fact]
    public void The_matching_key_is_unique_and_indexed()
    {
        var index = Assert.Single(
            Merchants().GetIndexes(),
            candidate => candidate.Properties.Count is 1
                && candidate.Properties[0].Name == nameof(Merchant.NormalisedKey));

        Assert.True(index.IsUnique);
    }

    [Fact]
    public void The_geocoding_queue_is_indexed()
    {
        Assert.Contains(
            Merchants().GetIndexes(),
            candidate => candidate.Properties.Count is 1
                && candidate.Properties[0].Name == nameof(Merchant.GeocodeStatus));
    }

    [Fact]
    public void The_address_columns_are_bounded_as_spec_7_5_bounds_them()
    {
        Assert.Equal(
            Merchant.AddressMaxLength,
            Merchants().FindProperty(nameof(Merchant.Address))!.GetMaxLength());

        Assert.Equal(
            Merchant.PostalCodeMaxLength,
            Merchants().FindProperty(nameof(Merchant.PostalCode))!.GetMaxLength());

        Assert.Equal(
            Merchant.CityMaxLength,
            Merchants().FindProperty(nameof(Merchant.City))!.GetMaxLength());
    }

    [Fact]
    public void The_country_is_two_characters_and_goes_through_the_converter()
    {
        var country = Merchants().FindProperty(nameof(Merchant.Country))!;

        Assert.Equal("CountryCode", country.GetColumnName());
        Assert.Equal($"char({CountryCode.Length})", country.GetColumnType());
        Assert.IsType<CountryCodeConverter>(country.GetValueConverter());
        Assert.True(country.IsNullable);
    }

    [Fact]
    public void The_geocode_status_is_the_tinyint_the_spec_lists()
    {
        var status = Merchants().FindProperty(nameof(Merchant.GeocodeStatus))!;

        Assert.Equal("tinyint", status.GetColumnType());
        Assert.False(status.IsNullable);
    }

    [Fact]
    public void The_geocoder_s_columns_are_mapped_and_writable()
    {
        var latitude = Merchants().FindProperty(nameof(Merchant.Latitude))!;
        var longitude = Merchants().FindProperty(nameof(Merchant.Longitude))!;
        var geocodedAt = Merchants().FindProperty(nameof(Merchant.GeocodedAtUtc))!;

        Assert.False(latitude.IsShadowProperty());
        Assert.False(longitude.IsShadowProperty());
        Assert.False(geocodedAt.IsShadowProperty());

        Assert.True(latitude.IsNullable);
        Assert.True(longitude.IsNullable);
        Assert.True(geocodedAt.IsNullable);

        Assert.Equal("decimal(9,6)", latitude.GetColumnType());
        Assert.Equal("decimal(9,6)", longitude.GetColumnType());
    }

    [Fact]
    public void A_merchant_s_default_category_is_mapped_and_writable()
    {
        using var context = CreateContext();

        var defaultCategoryId = Merchants().FindProperty(nameof(Merchant.DefaultCategoryId))!;

        Assert.False(defaultCategoryId.IsShadowProperty());
        Assert.True(defaultCategoryId.IsNullable);
        Assert.IsType<CategoryIdConverter>(defaultCategoryId.GetValueConverter());

        var foreignKey = Assert.Single(
            Merchants().GetForeignKeys(),
            candidate => candidate.PrincipalEntityType.ClrType == typeof(Category));

        Assert.Equal(DeleteBehavior.Restrict, foreignKey.DeleteBehavior);
        Assert.Empty(foreignKey.PrincipalEntityType.GetNavigations());
    }

    [Fact]
    public void A_merchant_belongs_to_nobody_and_is_filtered_by_nothing()
    {
        using var context = CreateContext();

        Assert.Empty(Merchants().GetDeclaredQueryFilters());
        Assert.DoesNotContain(
            Merchants().GetProperties(),
            property => property.Name.Contains("UserId", StringComparison.Ordinal));

        Assert.DoesNotContain(
            "DeletedAtUtc",
            context.Merchants.ToQueryString(),
            StringComparison.Ordinal);
    }

    [Fact]
    public void A_receipt_holds_a_nullable_merchant_id_through_the_converter()
    {
        using var context = CreateContext();

        var property = context.Model
            .FindEntityType(typeof(Receipt))!
            .FindProperty(nameof(Receipt.MerchantId))!;

        Assert.True(property.IsNullable);
        Assert.IsType<MerchantIdConverter>(property.GetValueConverter());
    }

    [Fact]
    public void The_receipt_s_foreign_key_into_the_directory_deletes_nothing()
    {
        using var context = CreateContext();

        var foreignKey = Assert.Single(
            context.Model.FindEntityType(typeof(Receipt))!.GetForeignKeys(),
            candidate => candidate.PrincipalEntityType.ClrType == typeof(Merchant));

        Assert.Equal(DeleteBehavior.Restrict, foreignKey.DeleteBehavior);
        Assert.Empty(foreignKey.PrincipalEntityType.GetNavigations());
    }
}
