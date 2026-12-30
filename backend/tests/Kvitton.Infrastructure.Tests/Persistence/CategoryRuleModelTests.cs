using Kvitton.Domain.Categories;
using Kvitton.Infrastructure.Persistence;
using Kvitton.Infrastructure.Persistence.Configurations;
using Kvitton.Infrastructure.Persistence.Converters;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Kvitton.Infrastructure.Tests.Persistence;

public class CategoryRuleModelTests
{
    private static readonly string[] ExpectedPatterns =
    [
        "ica", "coop", "willys", "hemköp", "lidl", "city gross", "systembolaget",
        "circle k", "okq8", "preem", "st1", "ingo",
        "apotek hjärtat", "kronans apotek", "apoteket",
        "h m", "lindex", "kappahl",
        "elgiganten", "power", "netonnet", "kjell company",
        "clas ohlson", "jula", "byggmax", "bauhaus",
        "ikea",
        "sl", "västtrafik", "sj", "stadium", "dressmann", "orient food", "willy s",
        "potatis", "päron", "persika", "nektarin", "plommon", "bananer", "vitkål",
        "mandel naturell", "cashew naturell", "snabbkaffe", "tunnbröd", "godmorgon apelsin",
        "avfallspåsar", "effekt klor", "kulörtvätt", "puma shuffle", "frank dandy",
    ];

    private static KvittonDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<KvittonDbContext>()
            .UseSqlServer()
            .Options;

        return new KvittonDbContext(options);
    }

    private static IEntityType CategoryRules()
    {
        using var context = CreateContext();

        return context.Model.FindEntityType(typeof(CategoryRule))!;
    }

    private static IEntityType CategoryRulesForSeedData()
    {
        using var context = CreateContext();

        return context.GetService<IDesignTimeModel>().Model.FindEntityType(typeof(CategoryRule))!;
    }

    [Fact]
    public void The_rule_table_is_mapped_under_the_name_the_spec_lists()
    {
        Assert.Equal("CategoryRules", CategoryRules().GetTableName());
    }

    [Fact]
    public void A_rule_id_is_a_uniqueidentifier_never_generated_by_the_database()
    {
        var id = CategoryRules().FindProperty(nameof(CategoryRule.Id))!;

        Assert.Equal(ValueGenerated.Never, id.ValueGenerated);
        Assert.IsType<CategoryRuleIdConverter>(id.GetValueConverter());
        Assert.Equal("uniqueidentifier", id.GetColumnType());
    }

    [Fact]
    public void Scope_and_match_type_are_tinyint_and_required()
    {
        var scope = CategoryRules().FindProperty(nameof(CategoryRule.Scope))!;
        var matchType = CategoryRules().FindProperty(nameof(CategoryRule.MatchType))!;

        Assert.False(scope.IsNullable);
        Assert.Equal("tinyint", scope.GetColumnType());

        Assert.False(matchType.IsNullable);
        Assert.Equal("tinyint", matchType.GetColumnType());
    }

    [Fact]
    public void The_pattern_is_required_and_bounded_as_the_spec_bounds_it()
    {
        var pattern = CategoryRules().FindProperty(nameof(CategoryRule.Pattern))!;

        Assert.False(pattern.IsNullable);
        Assert.Equal(CategoryRule.PatternMaxLength, pattern.GetMaxLength());
    }

    [Fact]
    public void Priority_created_at_and_times_applied_are_all_required()
    {
        Assert.False(CategoryRules().FindProperty(nameof(CategoryRule.Priority))!.IsNullable);
        Assert.False(CategoryRules().FindProperty(nameof(CategoryRule.CreatedAtUtc))!.IsNullable);
        Assert.False(CategoryRules().FindProperty(nameof(CategoryRule.TimesApplied))!.IsNullable);
    }

    [Fact]
    public void A_rules_category_cannot_be_deleted_out_from_under_it()
    {
        var foreignKey = Assert.Single(
            CategoryRules().GetForeignKeys(),
            candidate => candidate.PrincipalEntityType.ClrType == typeof(Category));

        Assert.False(foreignKey.Properties.Single().IsNullable);
        Assert.Equal(DeleteBehavior.Restrict, foreignKey.DeleteBehavior);
        Assert.Empty(foreignKey.PrincipalEntityType.GetNavigations());
    }

    [Fact]
    public void A_rules_owner_is_cascaded_from_the_account()
    {
        var userId = CategoryRules().FindProperty(nameof(CategoryRule.UserId))!;

        Assert.True(userId.IsNullable);

        var foreignKey = Assert.Single(
            CategoryRules().GetForeignKeys(),
            candidate => candidate.PrincipalEntityType.ClrType != typeof(Category));

        Assert.Equal(DeleteBehavior.Cascade, foreignKey.DeleteBehavior);
    }

    [Fact]
    public void Merchant_and_item_rules_are_seeded()
    {
        Assert.Equal(51, CategoryRulesForSeedData().GetSeedData().Count());
    }

    [Fact]
    public void Every_seeded_pattern_from_the_spec_is_present_and_none_repeats()
    {
        var patterns = CategoryRulesForSeedData().GetSeedData()
            .Select(row => (string)row[nameof(CategoryRule.Pattern)]!)
            .ToArray();

        Assert.Equal(ExpectedPatterns.Length, patterns.Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(
            ExpectedPatterns.OrderBy(p => p, StringComparer.Ordinal),
            patterns.OrderBy(p => p, StringComparer.Ordinal));
    }

    [Fact]
    public void Every_seeded_rule_is_a_system_merchant_contains_rule_with_no_owner_and_unused()
    {
        foreach (var row in CategoryRulesForSeedData().GetSeedData())
        {
            Assert.Equal(CategoryRuleScope.System, row[nameof(CategoryRule.Scope)]);
            Assert.Contains((CategoryRuleMatchType)row[nameof(CategoryRule.MatchType)]!, new[] { CategoryRuleMatchType.MerchantContains, CategoryRuleMatchType.ItemContains });
            Assert.Null(row[nameof(CategoryRule.UserId)]);
            Assert.Equal(0, (int)row[nameof(CategoryRule.TimesApplied)]!);
        }
    }

    [Fact]
    public void Every_seeded_rule_has_a_distinct_fixed_id()
    {
        var ids = CategoryRulesForSeedData().GetSeedData()
            .Select(row => ((CategoryRuleId)row[nameof(CategoryRule.Id)]!).Value)
            .ToArray();

        Assert.Equal(51, ids.Distinct().Count());
        Assert.DoesNotContain(Guid.Empty, ids);
    }

    [Fact]
    public void The_ica_rule_points_at_livsmedel_and_is_tried_first()
    {
        var ica = CategoryRulesForSeedData().GetSeedData()
            .Single(row => (string)row[nameof(CategoryRule.Pattern)]! == "ica");

        Assert.Equal(SystemCategoryIds.Livsmedel, ((CategoryId)ica[nameof(CategoryRule.CategoryId)]!).Value);
        Assert.Equal(1, (int)ica[nameof(CategoryRule.Priority)]!);
    }

    [Fact]
    public void H_and_M_normalises_through_MerchantName_like_any_other_brand()
    {
        var hAndM = CategoryRulesForSeedData().GetSeedData()
            .Single(row => ((CategoryId)row[nameof(CategoryRule.CategoryId)]!).Value == SystemCategoryIds.KladerSkor
                && (string)row[nameof(CategoryRule.Pattern)]! == "h m");

        Assert.NotNull(hAndM);
    }
}
