using Kvitton.Domain.Categories;

namespace Kvitton.Domain.Tests.Categories;

public class CategoryRuleTests
{
    private static readonly CategoryRuleId RuleId = new(Guid.NewGuid());
    private static readonly CategoryId Livsmedel = new(Guid.NewGuid());
    private static readonly DateTimeOffset CreatedAtUtc = new(2026, 8, 25, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public void A_system_rule_carries_everything_it_was_given()
    {
        var rule = CategoryRule.CreateSystem(
            RuleId, Livsmedel, CategoryRuleMatchType.MerchantContains, "ica", 1, CreatedAtUtc);

        Assert.Equal(RuleId, rule.Id);
        Assert.Equal(Livsmedel, rule.CategoryId);
        Assert.Equal(CategoryRuleMatchType.MerchantContains, rule.MatchType);
        Assert.Equal("ica", rule.Pattern);
        Assert.Equal(1, rule.Priority);
        Assert.Equal(CreatedAtUtc, rule.CreatedAtUtc);
    }

    [Fact]
    public void A_system_rule_applies_to_everyone_and_starts_unused()
    {
        var rule = CategoryRule.CreateSystem(
            RuleId, Livsmedel, CategoryRuleMatchType.MerchantContains, "ica", 1, CreatedAtUtc);

        Assert.Equal(CategoryRuleScope.System, rule.Scope);
        Assert.Null(rule.UserId);
        Assert.Equal(0, rule.TimesApplied);
    }

    [Fact]
    public void The_id_given_is_the_id_kept()
    {
        var id = new CategoryRuleId(Guid.NewGuid());

        var rule = CategoryRule.CreateSystem(
            id, Livsmedel, CategoryRuleMatchType.MerchantContains, "coop", 2, CreatedAtUtc);

        Assert.Equal(id, rule.Id);
    }

    [Fact]
    public void CreatedAtUtc_is_normalised_to_utc()
    {
        var withOffset = new DateTimeOffset(2026, 8, 25, 14, 0, 0, TimeSpan.FromHours(2));

        var rule = CategoryRule.CreateSystem(
            RuleId, Livsmedel, CategoryRuleMatchType.MerchantContains, "ica", 1, withOffset);

        Assert.Equal(TimeSpan.Zero, rule.CreatedAtUtc.Offset);
        Assert.Equal(withOffset.ToUniversalTime(), rule.CreatedAtUtc);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void A_pattern_is_required(string? pattern)
    {
        Assert.Throws<ArgumentException>(() => CategoryRule.CreateSystem(
            RuleId, Livsmedel, CategoryRuleMatchType.MerchantContains, pattern!, 1, CreatedAtUtc));
    }

    [Fact]
    public void A_pattern_longer_than_the_column_is_refused()
    {
        var tooLong = new string('a', CategoryRule.PatternMaxLength + 1);

        Assert.Throws<ArgumentException>(() => CategoryRule.CreateSystem(
            RuleId, Livsmedel, CategoryRuleMatchType.MerchantContains, tooLong, 1, CreatedAtUtc));
    }

    [Fact]
    public void A_pattern_exactly_as_long_as_the_column_is_kept()
    {
        var exact = new string('a', CategoryRule.PatternMaxLength);

        var rule = CategoryRule.CreateSystem(
            RuleId, Livsmedel, CategoryRuleMatchType.MerchantContains, exact, 1, CreatedAtUtc);

        Assert.Equal(exact, rule.Pattern);
    }

    [Fact]
    public void A_pattern_is_trimmed()
    {
        var rule = CategoryRule.CreateSystem(
            RuleId, Livsmedel, CategoryRuleMatchType.MerchantContains, "  ica  ", 1, CreatedAtUtc);

        Assert.Equal("ica", rule.Pattern);
    }

    [Fact]
    public void Recording_an_application_increments_the_counter()
    {
        var rule = CategoryRule.CreateSystem(
            RuleId, Livsmedel, CategoryRuleMatchType.MerchantContains, "ica", 1, CreatedAtUtc);

        rule.RecordApplication();

        Assert.Equal(1, rule.TimesApplied);

        rule.RecordApplication();
        rule.RecordApplication();

        Assert.Equal(3, rule.TimesApplied);
    }
}
