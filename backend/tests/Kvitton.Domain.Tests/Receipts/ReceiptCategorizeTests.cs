using Kvitton.Domain.Categories;
using Kvitton.Domain.Receipts;

namespace Kvitton.Domain.Tests.Receipts;

public class ReceiptCategorizeTests
{
    private static readonly Guid UserId = Guid.NewGuid();

    private static readonly DateTimeOffset UploadedAt = new(2026, 8, 25, 9, 0, 0, TimeSpan.Zero);

    private static readonly DateTimeOffset ReadAt = UploadedAt.AddMinutes(1);

    private static readonly CategoryId Livsmedel = new(Guid.NewGuid());

    private static readonly CategoryId Drycker = new(Guid.NewGuid());

    private static readonly CategoryId Snacks = new(Guid.NewGuid());

    [Fact]
    public void Nothing_matching_anything_lands_on_the_fallback()
    {
        var receipt = ReadWithNoMerchant();

        var decision = receipt.Categorize([], [], merchantDefaultCategoryId: null, ReadAt);

        Assert.Equal(Category.FallbackId, decision.CategoryId);
        Assert.False(decision.FromUserRule);
        Assert.Empty(decision.AppliedRuleIds);
        Assert.Equal(Category.FallbackId, receipt.CategoryId);
    }

    [Fact]
    public void Categorizing_stamps_updated_at()
    {
        var receipt = ReadWithNoMerchant();
        var stampedAt = ReadAt.AddSeconds(3);

        receipt.Categorize([], [], null, stampedAt);

        Assert.Equal(stampedAt, receipt.UpdatedAtUtc);
    }

    [Fact]
    public void A_merchant_default_wins_over_a_system_rule_that_would_also_match()
    {
        var receipt = Read("ICA Maxi Sickla");

        var rules = new[] { MerchantRule("ica", Livsmedel, priority: 1) };

        var decision = receipt.Categorize([], rules, merchantDefaultCategoryId: Drycker, ReadAt);

        Assert.Equal(Drycker, decision.CategoryId);
        Assert.False(decision.FromUserRule);
        Assert.Empty(decision.AppliedRuleIds);
    }

    [Fact]
    public void A_contains_rule_matches_a_substring_of_the_normalised_merchant_key()
    {
        var receipt = Read("ICA Maxi Sickla");

        var rule = MerchantRule("ica", Livsmedel, priority: 1);

        var decision = receipt.Categorize([], [rule], null, ReadAt);

        Assert.Equal(Livsmedel, decision.CategoryId);
        Assert.Equal([rule.Id], decision.AppliedRuleIds);
    }

    [Fact]
    public void An_exact_rule_is_tried_before_a_contains_rule_regardless_of_priority()
    {
        var receipt = Read("ICA");

        var exactRule = CategoryRule.CreateSystem(
            new CategoryRuleId(Guid.NewGuid()),
            Drycker,
            CategoryRuleMatchType.MerchantExact,
            "ica",
            priority: 99,
            UploadedAt);

        var rules = new[] { MerchantRule("ica", Livsmedel, priority: 1), exactRule };

        var decision = receipt.Categorize([], rules, null, ReadAt);

        Assert.Equal(Drycker, decision.CategoryId);
        Assert.Equal([exactRule.Id], decision.AppliedRuleIds);
    }

    [Fact]
    public void An_exact_rule_does_not_match_a_merchant_the_pattern_is_only_a_substring_of()
    {
        var receipt = Read("ICA Maxi Sickla");

        var rules = new[]
        {
            CategoryRule.CreateSystem(
                new CategoryRuleId(Guid.NewGuid()),
                Livsmedel,
                CategoryRuleMatchType.MerchantExact,
                "ica",
                priority: 1,
                UploadedAt),
        };

        var decision = receipt.Categorize([], rules, null, ReadAt);

        Assert.Equal(Category.FallbackId, decision.CategoryId);
        Assert.Empty(decision.AppliedRuleIds);
    }

    [Fact]
    public void The_lowest_priority_matching_merchant_rule_wins_among_equal_match_types()
    {
        var receipt = Read("ICA Maxi Sickla");

        var icaRule = MerchantRule("ica", Livsmedel, priority: 1);
        var rules = new[] { MerchantRule("maxi", Drycker, priority: 5), icaRule };

        var decision = receipt.Categorize([], rules, null, ReadAt);

        Assert.Equal(Livsmedel, decision.CategoryId);
        Assert.Equal([icaRule.Id], decision.AppliedRuleIds);
    }

    [Fact]
    public void A_merchant_rule_that_does_not_match_leaves_the_chain_to_fall_through()
    {
        var receipt = Read("Clas Ohlson");

        var rules = new[] { MerchantRule("ica", Livsmedel, priority: 1) };

        var decision = receipt.Categorize([], rules, null, ReadAt);

        Assert.Equal(Category.FallbackId, decision.CategoryId);
        Assert.Empty(decision.AppliedRuleIds);
    }

    [Fact]
    public void A_receipt_with_no_merchant_cannot_match_a_merchant_rule()
    {
        var receipt = ReadWithNoMerchant();

        var rules = new[] { MerchantRule("ica", Livsmedel, priority: 1) };

        var decision = receipt.Categorize([], rules, null, ReadAt);

        Assert.Equal(Category.FallbackId, decision.CategoryId);
        Assert.Empty(decision.AppliedRuleIds);
    }

    [Fact]
    public void The_receipt_takes_the_category_with_the_largest_matched_share()
    {
        var receipt = ReadWithItems(
            ("Kaffe", 100m),
            ("Choklad", 30m),
            ("Choklad Extra", 40m));

        var kaffeRule = ItemRule("kaffe", Drycker, priority: 1);
        var rules = new[] { kaffeRule, ItemRule("choklad", Snacks, priority: 2) };

        var decision = receipt.Categorize([], rules, null, ReadAt);

        Assert.Equal(Drycker, decision.CategoryId);
        Assert.Equal(Drycker, receipt.Items[0].CategoryId);
        Assert.Equal(Snacks, receipt.Items[1].CategoryId);
        Assert.Equal(Snacks, receipt.Items[2].CategoryId);

        Assert.Equal([kaffeRule.Id], decision.AppliedRuleIds);
    }

    [Fact]
    public void Every_rule_behind_the_winning_share_is_named_applied()
    {
        var receipt = ReadWithItems(
            ("Kaffe", 50m),
            ("Juice", 60m),
            ("Choklad", 5m));

        var kaffeRule = ItemRule("kaffe", Drycker, priority: 1);
        var juiceRule = ItemRule("juice", Drycker, priority: 2);
        var rules = new[] { kaffeRule, juiceRule, ItemRule("choklad", Snacks, priority: 3) };

        var decision = receipt.Categorize([], rules, null, ReadAt);

        Assert.Equal(Drycker, decision.CategoryId);
        Assert.Equal(2, decision.AppliedRuleIds.Count);
        Assert.Contains(kaffeRule.Id, decision.AppliedRuleIds);
        Assert.Contains(juiceRule.Id, decision.AppliedRuleIds);
    }

    [Fact]
    public void An_item_matching_two_rules_takes_the_lower_priority_one()
    {
        var receipt = ReadWithItems(("Kaffe Choklad", 10m));

        var rules = new[]
        {
            ItemRule("kaffe", Drycker, priority: 1),
            ItemRule("choklad", Snacks, priority: 2),
        };

        receipt.Categorize([], rules, null, ReadAt);

        Assert.Equal(Drycker, receipt.Items[0].CategoryId);
    }

    [Fact]
    public void An_item_matching_nothing_keeps_no_category_and_contributes_no_share()
    {
        var receipt = ReadWithItems(("Kaffe", 5m), ("Tvättmedel", 500m));

        var kaffeRule = ItemRule("kaffe", Drycker, priority: 1);

        var decision = receipt.Categorize([], [kaffeRule], null, ReadAt);

        Assert.Equal(Drycker, decision.CategoryId);
        Assert.Null(receipt.Items[1].CategoryId);
        Assert.Equal([kaffeRule.Id], decision.AppliedRuleIds);
    }

    [Fact]
    public void No_item_matching_anything_falls_through_to_the_fallback()
    {
        var receipt = ReadWithItems(("Tvättmedel", 500m));

        var rules = new[] { ItemRule("kaffe", Drycker, priority: 1) };

        var decision = receipt.Categorize([], rules, null, ReadAt);

        Assert.Equal(Category.FallbackId, decision.CategoryId);
        Assert.Null(receipt.Items[0].CategoryId);
        Assert.Empty(decision.AppliedRuleIds);
    }

    [Fact]
    public void Step_4_does_not_run_once_step_3_has_already_answered()
    {
        var receipt = ReadWithItems(("Kaffe", 10m), merchantName: "ICA Maxi Sickla");

        var icaRule = MerchantRule("ica", Livsmedel, priority: 1);
        var rules = new[] { icaRule, ItemRule("kaffe", Drycker, priority: 2) };

        var decision = receipt.Categorize([], rules, null, ReadAt);

        Assert.Equal(Livsmedel, decision.CategoryId);
        Assert.Null(receipt.Items[0].CategoryId);
        Assert.Equal([icaRule.Id], decision.AppliedRuleIds);
    }

    [Fact]
    public void A_personal_rule_wins_over_a_system_rule_that_would_also_match()
    {
        var receipt = Read("ICA Maxi Sickla");

        var userRule = UserRule("ica maxi sickla", Snacks);
        var systemRules = new[] { MerchantRule("ica", Livsmedel, priority: 1) };

        var decision = receipt.Categorize([userRule], systemRules, merchantDefaultCategoryId: Drycker, ReadAt);

        Assert.Equal(Snacks, decision.CategoryId);
        Assert.True(decision.FromUserRule);
        Assert.Equal([userRule.Id], decision.AppliedRuleIds);
    }

    [Fact]
    public void A_personal_rule_for_a_different_merchant_does_not_match()
    {
        var receipt = Read("ICA Maxi Sickla");

        var userRules = new[] { UserRule("coop", Snacks) };

        var decision = receipt.Categorize(userRules, [], merchantDefaultCategoryId: Drycker, ReadAt);

        Assert.Equal(Drycker, decision.CategoryId);
        Assert.False(decision.FromUserRule);
        Assert.Empty(decision.AppliedRuleIds);
    }

    [Fact]
    public void A_personal_rule_belonging_to_a_different_user_is_not_treated_as_this_users()
    {
        var receipt = Read("ICA Maxi Sickla");

        var someoneElsesRule = CategoryRule.CreateUserRule(
            new CategoryRuleId(Guid.NewGuid()),
            Guid.NewGuid(),
            Snacks,
            "ica maxi sickla",
            UploadedAt);

        var decision = receipt.Categorize(
            [someoneElsesRule], [], merchantDefaultCategoryId: Drycker, ReadAt);

        Assert.Equal(Drycker, decision.CategoryId);
        Assert.False(decision.FromUserRule);
        Assert.Empty(decision.AppliedRuleIds);
    }

    [Fact]
    public void A_system_scoped_row_handed_in_as_a_user_rule_is_not_treated_as_one()
    {
        var receipt = Read("ICA Maxi Sickla");

        var wouldBeUserRule = new[] { MerchantRule("ica", Snacks, priority: 1) };

        var decision = receipt.Categorize(wouldBeUserRule, [], merchantDefaultCategoryId: Drycker, ReadAt);

        Assert.Equal(Drycker, decision.CategoryId);
        Assert.Empty(decision.AppliedRuleIds);
    }

    [Fact]
    public void Null_rule_lists_are_refused()
    {
        var receipt = ReadWithNoMerchant();

        Assert.Throws<ArgumentNullException>(() => receipt.Categorize(null!, [], null, ReadAt));
        Assert.Throws<ArgumentNullException>(() => receipt.Categorize([], null!, null, ReadAt));
    }

    [Theory]
    [InlineData(ReceiptStatus.Uploaded)]
    [InlineData(ReceiptStatus.Queued)]
    [InlineData(ReceiptStatus.WaitingForQuota)]
    [InlineData(ReceiptStatus.NeedsReview)]
    [InlineData(ReceiptStatus.Confirmed)]
    [InlineData(ReceiptStatus.Failed)]
    public void A_receipt_that_is_not_being_processed_cannot_be_categorized(ReceiptStatus status)
    {
        var receipt = InStatus(status);

        Assert.Throws<InvalidReceiptOperationException>(
            () => receipt.Categorize([], [], null, ReadAt));
    }

    private static CategoryRule MerchantRule(string pattern, CategoryId categoryId, int priority) =>
        CategoryRule.CreateSystem(
            new CategoryRuleId(Guid.NewGuid()),
            categoryId,
            CategoryRuleMatchType.MerchantContains,
            pattern,
            priority,
            UploadedAt);

    private static CategoryRule UserRule(string normalisedMerchantKey, CategoryId categoryId) =>
        CategoryRule.CreateUserRule(
            new CategoryRuleId(Guid.NewGuid()),
            UserId,
            categoryId,
            normalisedMerchantKey,
            UploadedAt);

    private static CategoryRule ItemRule(string pattern, CategoryId categoryId, int priority) =>
        CategoryRule.CreateSystem(
            new CategoryRuleId(Guid.NewGuid()),
            categoryId,
            CategoryRuleMatchType.ItemContains,
            pattern,
            priority,
            UploadedAt);

    private static Receipt Read(string merchantName)
    {
        var receipt = InStatus(ReceiptStatus.Processing);

        receipt.RecordExtraction(
            new ReceiptReading
            {
                Merchant = ExtractedField<MerchantName>.Extracted(
                    MerchantName.From(merchantName),
                    0.9m),
            },
            ReadAt);

        return receipt;
    }

    private static Receipt ReadWithNoMerchant()
    {
        var receipt = InStatus(ReceiptStatus.Processing);

        receipt.RecordExtraction(new ReceiptReading(), ReadAt);

        return receipt;
    }

    private static Receipt ReadWithItems(
        params (string Description, decimal TotalPrice)[] items) =>
        ReadWithItems(items, merchantName: null);

    private static Receipt ReadWithItems(
        (string Description, decimal TotalPrice) item,
        string merchantName) =>
        ReadWithItems([item], merchantName);

    private static Receipt ReadWithItems(
        (string Description, decimal TotalPrice)[] items,
        string? merchantName)
    {
        var receipt = InStatus(ReceiptStatus.Processing);

        receipt.RecordExtraction(
            new ReceiptReading
            {
                Merchant = merchantName is null
                    ? null
                    : ExtractedField<MerchantName>.Extracted(
                        MerchantName.From(merchantName),
                        0.9m),
                Items =
                [
                    .. items.Select(item => new ReceiptItemReading(
                        ReceiptItemValues.From(item.Description, totalPrice: item.TotalPrice),
                        Confidence: null)),
                ],
            },
            ReadAt);

        return receipt;
    }

    private static Receipt InStatus(ReceiptStatus status)
    {
        var receipt = Receipt.Upload(ReceiptId.New(), UserId, UploadedAt);

        if (status is ReceiptStatus.Uploaded)
        {
            return receipt;
        }

        receipt.Queue(UploadedAt.AddSeconds(1));

        switch (status)
        {
            case ReceiptStatus.Queued:
                return receipt;

            case ReceiptStatus.WaitingForQuota:
                receipt.WaitForQuota(
                    ReceiptWaitingReason.MonthlyFreeQuotaExhausted,
                    UploadedAt.AddSeconds(11),
                    null);
                return receipt;

            default:
                receipt.BeginProcessing(UploadedAt.AddSeconds(11));
                break;
        }

        if (status is ReceiptStatus.Failed)
        {
            receipt.Fail(ReceiptFailureReason.ProviderError, UploadedAt.AddSeconds(14));
            return receipt;
        }

        if (status is ReceiptStatus.Processing)
        {
            return receipt;
        }

        receipt.CompleteExtraction(UploadedAt.AddSeconds(14));

        if (status is ReceiptStatus.NeedsReview)
        {
            return receipt;
        }

        receipt.Confirm(UploadedAt.AddSeconds(20));

        return receipt;
    }
}
