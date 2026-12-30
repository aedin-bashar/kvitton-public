using Kvitton.Domain.Categories;

namespace Kvitton.Domain.Tests.Categories;

public class SystemCategoryRuleEditTests
{
    private static readonly CategoryId Livsmedel = new(Guid.NewGuid());
    private static readonly CategoryId Drivmedel = new(Guid.NewGuid());
    private static readonly DateTimeOffset CreatedAtUtc = new(2026, 8, 25, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Editing_re_points_re_types_and_re_prioritises()
    {
        var rule = CategoryRule.CreateSystem(
            CategoryRuleId.New(), Livsmedel, CategoryRuleMatchType.MerchantContains, "circle k", 8,
            CreatedAtUtc);

        rule.EditSystem(Drivmedel, CategoryRuleMatchType.MerchantExact, "circle k sverige", 3);

        Assert.Equal(Drivmedel, rule.CategoryId);
        Assert.Equal(CategoryRuleMatchType.MerchantExact, rule.MatchType);
        Assert.Equal("circle k sverige", rule.Pattern);
        Assert.Equal(3, rule.Priority);
    }

    [Fact]
    public void Editing_leaves_times_applied_and_created_at_alone()
    {
        var rule = CategoryRule.CreateSystem(
            CategoryRuleId.New(), Livsmedel, CategoryRuleMatchType.MerchantContains, "ica", 1,
            CreatedAtUtc);
        rule.RecordApplication();
        rule.RecordApplication();

        rule.EditSystem(Livsmedel, CategoryRuleMatchType.MerchantContains, "ica maxi", 1);

        Assert.Equal(2, rule.TimesApplied);
        Assert.Equal(CreatedAtUtc, rule.CreatedAtUtc);
    }

    [Fact]
    public void Editing_a_users_own_learned_rule_this_way_is_refused()
    {
        var learned = CategoryRule.CreateUserRule(
            CategoryRuleId.New(), Guid.NewGuid(), Livsmedel, "ica maxi sickla", CreatedAtUtc);

        Assert.Throws<InvalidOperationException>(
            () => learned.EditSystem(Drivmedel, CategoryRuleMatchType.MerchantExact, "circle k", 0));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Editing_with_no_pattern_is_refused(string? pattern)
    {
        var rule = CategoryRule.CreateSystem(
            CategoryRuleId.New(), Livsmedel, CategoryRuleMatchType.MerchantContains, "ica", 1,
            CreatedAtUtc);

        Assert.Throws<ArgumentException>(
            () => rule.EditSystem(Livsmedel, CategoryRuleMatchType.MerchantContains, pattern!, 1));
    }
}
