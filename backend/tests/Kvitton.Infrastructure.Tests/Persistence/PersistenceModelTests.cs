using Kvitton.Infrastructure.Identity;
using Kvitton.Infrastructure.Persistence;
using Kvitton.Infrastructure.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Kvitton.Infrastructure.Tests.Persistence;

public class PersistenceModelTests
{
    private static IModel BuildModel()
    {
        var options = new DbContextOptionsBuilder<KvittonDbContext>()
            .UseSqlServer()
            .Options;

        using var context = new KvittonDbContext(options);
        return context.Model;
    }

    private static IEntityType Entity<T>() => BuildModel().FindEntityType(typeof(T))!;

    [Fact]
    public void The_three_tables_are_mapped_under_the_names_the_spec_lists()
    {
        Assert.Equal("UserProfiles", Entity<UserProfile>().GetTableName());
        Assert.Equal("RefreshTokens", Entity<RefreshToken>().GetTableName());
        Assert.Equal("AppSettings", Entity<AppSetting>().GetTableName());
    }

    [Fact]
    public void A_user_can_only_have_one_profile()
    {
        var index = Assert.Single(Entity<UserProfile>().GetIndexes());

        Assert.Equal("UserId", Assert.Single(index.Properties).Name);
        Assert.True(index.IsUnique);
    }

    [Fact]
    public void Profile_currency_uses_the_same_char_3_column_as_receipts()
    {
        Assert.Equal("char(3)", Entity<UserProfile>().FindProperty(nameof(UserProfile.CurrencyCode))!.GetColumnType());
    }

    [Fact]
    public void Home_location_uses_the_same_column_types_as_merchants()
    {
        var entity = Entity<UserProfile>();

        Assert.Equal(120, entity.FindProperty(nameof(UserProfile.HomeCity))!.GetMaxLength());
        Assert.Equal("char(2)", entity.FindProperty(nameof(UserProfile.HomeCountryCode))!.GetColumnType());
        Assert.Equal("decimal(9,6)", entity.FindProperty(nameof(UserProfile.HomeLatitude))!.GetColumnType());
        Assert.Equal("decimal(9,6)", entity.FindProperty(nameof(UserProfile.HomeLongitude))!.GetColumnType());
    }

    [Fact]
    public void Every_home_location_column_is_optional()
    {
        var entity = Entity<UserProfile>();

        Assert.All(
            new[]
            {
                nameof(UserProfile.HomeCity),
                nameof(UserProfile.HomeCountryCode),
                nameof(UserProfile.HomeLatitude),
                nameof(UserProfile.HomeLongitude),
                nameof(UserProfile.HomeGeocodedAtUtc),
            },
            name => Assert.True(entity.FindProperty(name)!.IsNullable, $"{name} should be nullable"));
    }

    [Fact]
    public void The_profile_stores_no_coordinates_the_user_did_not_ask_for()
    {
        var coordinateColumns = Entity<UserProfile>().GetProperties()
            .Where(p => p.GetColumnType() == "decimal(9,6)")
            .Select(p => p.Name)
            .OrderBy(name => name)
            .ToArray();

        Assert.Equal([nameof(UserProfile.HomeLatitude), nameof(UserProfile.HomeLongitude)], coordinateColumns);
    }

    [Fact]
    public void Refresh_tokens_are_stored_as_a_unique_sha256_hash()
    {
        var entity = Entity<RefreshToken>();

        Assert.Equal("binary(32)", entity.FindProperty(nameof(RefreshToken.TokenHash))!.GetColumnType());

        var hashIndex = Assert.Single(
            entity.GetIndexes(),
            i => i.Properties.Count == 1 && i.Properties[0].Name == nameof(RefreshToken.TokenHash));
        Assert.True(hashIndex.IsUnique);
    }

    [Fact]
    public void Deleting_an_account_takes_its_profile_and_tokens_with_it()
    {
        Assert.Equal(DeleteBehavior.Cascade, UserForeignKey<UserProfile>().DeleteBehavior);
        Assert.Equal(DeleteBehavior.Cascade, UserForeignKey<RefreshToken>().DeleteBehavior);

        static IForeignKey UserForeignKey<T>() =>
            Assert.Single(Entity<T>().GetForeignKeys(), fk => fk.PrincipalEntityType.ClrType == typeof(ApplicationUser));
    }

    [Fact]
    public void The_token_replacement_link_does_not_cascade()
    {
        var selfReference = Assert.Single(
            Entity<RefreshToken>().GetForeignKeys(),
            fk => fk.PrincipalEntityType.ClrType == typeof(RefreshToken));

        Assert.Equal(nameof(RefreshToken.ReplacedByTokenId), Assert.Single(selfReference.Properties).Name);
        Assert.Equal(DeleteBehavior.NoAction, selfReference.DeleteBehavior);
    }

    [Fact]
    public void App_settings_are_keyed_by_name_and_outlive_the_admin_who_set_them()
    {
        var entity = Entity<AppSetting>();

        Assert.Equal(nameof(AppSetting.Key), Assert.Single(entity.FindPrimaryKey()!.Properties).Name);
        Assert.Equal(100, entity.FindProperty(nameof(AppSetting.Key))!.GetMaxLength());
        Assert.Equal(1000, entity.FindProperty(nameof(AppSetting.Value))!.GetMaxLength());

        Assert.Empty(entity.GetForeignKeys());
        Assert.True(entity.FindProperty(nameof(AppSetting.UpdatedByUserId))!.IsNullable);
    }
}
