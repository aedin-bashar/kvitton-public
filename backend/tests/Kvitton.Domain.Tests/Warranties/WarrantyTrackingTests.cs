using Kvitton.Domain.Receipts;
using Kvitton.Domain.Warranties;

namespace Kvitton.Domain.Tests.Warranties;

public class WarrantyTrackingTests
{
    private static readonly Guid User = Guid.NewGuid();
    private static readonly ReceiptId Receipt = ReceiptId.New();
    private static readonly DateOnly Bought = new(2026, 1, 15);

    private static WarrantyTracking AWarranty() =>
        WarrantyTracking.Create(
            WarrantyTrackingId.New(),
            User,
            Receipt,
            receiptItemId: null,
            "Kaffebryggare",
            warrantyMonths: 24,
            Bought,
            note: null);

    [Fact]
    public void A_new_warranty_carries_everything_it_was_given_and_derives_its_expiry()
    {
        var id = WarrantyTrackingId.New();
        var item = Guid.NewGuid();

        var warranty = WarrantyTracking.Create(
            id, User, Receipt, item, "  Kaffebryggare  ", 24, Bought, "  kvitto i lådan  ");

        Assert.Equal(id, warranty.Id);
        Assert.Equal(User, warranty.UserId);
        Assert.Equal(Receipt, warranty.ReceiptId);
        Assert.Equal(item, warranty.ReceiptItemId);
        Assert.Equal("Kaffebryggare", warranty.ProductName);
        Assert.Equal(24, warranty.WarrantyMonths);
        Assert.Equal(Bought, warranty.PurchaseDate);
        Assert.Equal(new DateOnly(2028, 1, 15), warranty.ExpiresOn);
        Assert.Equal("kvitto i lådan", warranty.Note);
        Assert.Null(warranty.ReminderSentAtUtc);
    }

    [Fact]
    public void A_blank_note_becomes_null()
    {
        var warranty = WarrantyTracking.Create(
            WarrantyTrackingId.New(), User, Receipt, null, "Stol", 12, Bought, "   ");

        Assert.Null(warranty.Note);
    }

    [Fact]
    public void A_warranty_must_belong_to_a_real_user()
    {
        Assert.Throws<ArgumentException>(() => WarrantyTracking.Create(
            WarrantyTrackingId.New(), Guid.Empty, Receipt, null, "Stol", 12, Bought, null));
    }

    [Fact]
    public void The_empty_guid_is_not_a_line_reference()
    {
        Assert.Throws<ArgumentException>(() => WarrantyTracking.Create(
            WarrantyTrackingId.New(), User, Receipt, Guid.Empty, "Stol", 12, Bought, null));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void A_warranty_needs_the_name_of_what_it_covers(string productName)
    {
        Assert.Throws<ArgumentException>(() => WarrantyTracking.Create(
            WarrantyTrackingId.New(), User, Receipt, null, productName, 12, Bought, null));
    }

    [Fact]
    public void A_product_name_longer_than_the_column_is_refused()
    {
        Assert.Throws<ArgumentException>(() => WarrantyTracking.Create(
            WarrantyTrackingId.New(), User, Receipt, null, new string('x', 301), 12, Bought, null));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(601)]
    public void A_warranty_length_outside_one_to_600_months_is_refused(int months)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => WarrantyTracking.Create(
            WarrantyTrackingId.New(), User, Receipt, null, "Stol", months, Bought, null));
    }

    [Fact]
    public void A_warranty_needs_a_real_purchase_date()
    {
        Assert.Throws<ArgumentException>(() => WarrantyTracking.Create(
            WarrantyTrackingId.New(), User, Receipt, null, "Stol", 12, default, null));
    }

    [Fact]
    public void A_note_longer_than_the_column_is_refused()
    {
        Assert.Throws<ArgumentException>(() => WarrantyTracking.Create(
            WarrantyTrackingId.New(), User, Receipt, null, "Stol", 12, Bought, new string('x', 1001)));
    }

    [Fact]
    public void Revise_replaces_name_length_and_note_and_recomputes_expiry_from_the_same_purchase_date()
    {
        var warranty = AWarranty();

        warranty.Revise("Espressomaskin", 36, "utökad garanti");

        Assert.Equal("Espressomaskin", warranty.ProductName);
        Assert.Equal(36, warranty.WarrantyMonths);
        Assert.Equal("utökad garanti", warranty.Note);
        Assert.Equal(Bought, warranty.PurchaseDate);
        Assert.Equal(new DateOnly(2029, 1, 15), warranty.ExpiresOn);
    }

    [Fact]
    public void Revise_can_clear_the_note()
    {
        var warranty = WarrantyTracking.Create(
            WarrantyTrackingId.New(), User, Receipt, null, "Stol", 12, Bought, "en anteckning");

        warranty.Revise("Stol", 12, null);

        Assert.Null(warranty.Note);
    }

    [Fact]
    public void Revise_refuses_a_length_outside_the_range()
    {
        var warranty = AWarranty();

        Assert.Throws<ArgumentOutOfRangeException>(() => warranty.Revise("Stol", 0, null));
    }

    [Fact]
    public void HasExpired_turns_true_the_day_after_the_expiry()
    {
        var warranty = AWarranty();

        Assert.False(warranty.HasExpiredAsOf(new DateOnly(2028, 1, 15)));
        Assert.True(warranty.HasExpiredAsOf(new DateOnly(2028, 1, 16)));
    }

    [Fact]
    public void DaysUntilExpiry_counts_down_and_goes_negative()
    {
        var warranty = AWarranty();

        Assert.Equal(0, warranty.DaysUntilExpiry(new DateOnly(2028, 1, 15)));
        Assert.Equal(10, warranty.DaysUntilExpiry(new DateOnly(2028, 1, 5)));
        Assert.Equal(-3, warranty.DaysUntilExpiry(new DateOnly(2028, 1, 18)));
    }

    [Fact]
    public void MarkReminderSent_records_the_instant_the_reminder_went_out()
    {
        var warranty = AWarranty();
        var sentAt = new DateTimeOffset(2027, 12, 16, 8, 0, 0, TimeSpan.Zero);

        warranty.MarkReminderSent(sentAt);

        Assert.Equal(sentAt, warranty.ReminderSentAtUtc);
    }

    [Fact]
    public void MarkReminderSent_refuses_the_default_instant()
    {
        var warranty = AWarranty();

        Assert.Throws<ArgumentException>(() => warranty.MarkReminderSent(default));
    }

    [Fact]
    public void Revise_leaves_a_reminder_already_sent_alone()
    {
        var warranty = AWarranty();
        var sentAt = new DateTimeOffset(2027, 12, 16, 8, 0, 0, TimeSpan.Zero);
        warranty.MarkReminderSent(sentAt);

        warranty.Revise("Espressomaskin", 36, null);

        Assert.Equal(sentAt, warranty.ReminderSentAtUtc);
    }
}
