using Kvitton.Domain.Categories;
using Kvitton.Domain.Merchants;
using Kvitton.Domain.Receipts;

namespace Kvitton.Domain.Tests.Receipts;

public class ReceiptCategoryRecoveryTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 18, 12, 0, 0, TimeSpan.Zero);
    private static readonly CategoryId Clothes = new(Guid.NewGuid());
    private static CategoryRule Rule => CategoryRule.CreateSystem(new CategoryRuleId(Guid.NewGuid()),
        Clothes, CategoryRuleMatchType.MerchantContains, "stadium", 1, Now);

    [Fact]
    public void A_legacy_fallback_default_does_not_block_a_useful_rule()
    {
        var receipt = Read();
        receipt.Categorize([], [Rule], Category.FallbackId, Now);
        Assert.Equal(Clothes, receipt.CategoryId);
        Assert.False(receipt.CategoryProtectedByUser);
    }

    [Fact]
    public void Fallback_is_not_cached_and_an_old_fallback_can_be_replaced()
    {
        var merchant = Merchant.FirstSeen(MerchantName.From("Stadium Outlet"), Now);
        merchant.SetDefaultCategory(Category.FallbackId);
        Assert.Null(merchant.DefaultCategoryId);
        typeof(Merchant).GetProperty(nameof(Merchant.DefaultCategoryId))!.SetValue(merchant, Category.FallbackId);
        merchant.SetDefaultCategory(Clothes);
        Assert.Equal(Clothes, merchant.DefaultCategoryId);
        merchant.SetDefaultCategory(Category.FallbackId);
        Assert.Equal(Clothes, merchant.DefaultCategoryId);
    }

    [Fact]
    public void A_saved_fallback_can_improve_once_without_touching_the_reading_or_status()
    {
        var receipt = Read(); receipt.CompleteExtraction(Now);
        var reading = receipt.Merchant;
        Assert.NotNull(receipt.RefreshAutomaticCategory([], [Rule], Category.FallbackId, Now.AddMinutes(1)));
        Assert.Equal(Clothes, receipt.CategoryId);
        Assert.Equal(ReceiptStatus.NeedsReview, receipt.Status);
        Assert.Equal(reading, receipt.Merchant);
        Assert.False(receipt.AnalysisProtectedByUser);
        Assert.Equal(Receipt.CurrentCategoryClassificationRevision, receipt.CategoryClassificationRevision);
        Assert.Null(receipt.RefreshAutomaticCategory([], [], null, Now.AddMinutes(2)));
    }

    [Fact]
    public void Unrecognised_receipts_are_marked_attempted_and_not_retried_forever()
    {
        var receipt = Read(); receipt.CompleteExtraction(Now);
        receipt.RefreshAutomaticCategory([], [], null, Now);
        Assert.Equal(Category.FallbackId, receipt.CategoryId);
        Assert.False(receipt.CanRefreshCategory);
    }

    [Fact]
    public void Explicit_other_is_protected_even_when_it_is_already_the_category()
    {
        var receipt = Read(); receipt.CompleteExtraction(Now);
        typeof(Receipt).GetProperty(nameof(Receipt.CategoryId))!.SetValue(receipt, Category.FallbackId);
        Assert.False(receipt.CorrectCategory(Category.FallbackId, Now.AddMinutes(1)));
        Assert.True(receipt.CategoryProtectedByUser);
        Assert.Null(receipt.RefreshAutomaticCategory([], [Rule], null, Now.AddMinutes(2)));
        Assert.Equal(Category.FallbackId, receipt.CategoryId);
    }

    [Fact]
    public void A_personal_other_rule_wins_over_shared_merchant_rules()
    {
        var receipt = Read(); receipt.CompleteExtraction(Now);
        var personal = CategoryRule.CreateUserRule(new CategoryRuleId(Guid.NewGuid()), receipt.UserId,
            Category.FallbackId, "stadium outlet", Now);
        receipt.RefreshAutomaticCategory([personal], [Rule], Clothes, Now);
        Assert.Equal(Category.FallbackId, receipt.CategoryId);
    }

    [Fact]
    public void A_reviewed_but_not_manually_categorised_receipt_may_improve()
    {
        var receipt = Read(); receipt.CompleteExtraction(Now); receipt.Confirm(Now);
        receipt.RefreshAutomaticCategory([], [Rule], null, Now.AddMinutes(1));
        Assert.Equal(Clothes, receipt.CategoryId);
        Assert.Equal(ReceiptStatus.Confirmed, receipt.Status);
        Assert.Equal(Now, receipt.ConfirmedAtUtc);
    }

    private static Receipt Read()
    {
        var receipt = Receipt.Upload(ReceiptId.New(), Guid.NewGuid(), Now);
        receipt.Queue(Now); receipt.BeginProcessing(Now);
        receipt.RecordExtraction(new ReceiptReading
        {
            Merchant = ExtractedField<MerchantName>.Extracted(MerchantName.From("Stadium Outlet"), 0.98m),
        }, Now);
        return receipt;
    }
}
