using Kvitton.Application.Reminders;
using Kvitton.Domain.Receipts;
using Kvitton.Domain.Warranties;
using Kvitton.Infrastructure.Notifications;

namespace Kvitton.Infrastructure.Tests.Notifications;

public class ExpiryReminderNotifierTests
{
    private static readonly Guid User = Guid.NewGuid();
    private static readonly DateOnly Today = new(2026, 6, 1);

    private static DueWarranty Warranty(string name, DateOnly expiresOn) =>
        new(WarrantyTrackingId.New(), User, name, expiresOn);

    private static ClosingReturnWindow Window(string? shop, DateOnly deadline) =>
        new(ReceiptId.New(), User, shop, deadline);

    [Fact]
    public void The_message_lists_every_warranty_with_its_expiry_date()
    {
        var digest = new ExpiryReminderDigest(
            User,
            Today,
            [Warranty("Kaffebryggare", new DateOnly(2026, 6, 20)), Warranty("Cykel", new DateOnly(2026, 6, 25))],
            []);

        var message = ExpiryReminderNotifier.Compose("someone@example.com", digest);

        Assert.Equal("someone@example.com", message.To);
        Assert.Equal("Påminnelse från Kvitton", message.Subject);
        Assert.Contains("Kaffebryggare", message.Body, StringComparison.Ordinal);
        Assert.Contains("2026-06-20", message.Body, StringComparison.Ordinal);
        Assert.Contains("Cykel", message.Body, StringComparison.Ordinal);
        Assert.Contains("2026-06-25", message.Body, StringComparison.Ordinal);
        Assert.Contains("garantin går ut", message.Body, StringComparison.Ordinal);
    }

    [Fact]
    public void The_message_lists_every_closing_return_window_with_the_shop_and_the_deadline()
    {
        var digest = new ExpiryReminderDigest(
            User,
            Today,
            [],
            [Window("ICA Maxi", new DateOnly(2026, 6, 5))]);

        var message = ExpiryReminderNotifier.Compose("x@example.com", digest);

        Assert.Contains("ICA Maxi", message.Body, StringComparison.Ordinal);
        Assert.Contains("2026-06-05", message.Body, StringComparison.Ordinal);
        Assert.Contains("öppet köp", message.Body, StringComparison.Ordinal);
    }

    [Fact]
    public void A_return_window_whose_receipt_named_no_shop_still_reads()
    {
        var digest = new ExpiryReminderDigest(
            User,
            Today,
            [],
            [Window(null, new DateOnly(2026, 6, 5))]);

        var message = ExpiryReminderNotifier.Compose("x@example.com", digest);

        Assert.Contains("okänd butik", message.Body, StringComparison.Ordinal);
    }

    [Fact]
    public void A_section_with_nothing_in_it_is_left_out()
    {
        var digest = new ExpiryReminderDigest(
            User,
            Today,
            [Warranty("Kaffebryggare", new DateOnly(2026, 6, 20))],
            []);

        var message = ExpiryReminderNotifier.Compose("x@example.com", digest);

        Assert.DoesNotContain("öppet köp", message.Body, StringComparison.Ordinal);
    }

    [Fact]
    public void With_no_language_code_the_message_is_swedish()
    {
        var digest = new ExpiryReminderDigest(
            User,
            Today,
            [Warranty("Kaffebryggare", new DateOnly(2026, 6, 20))],
            []);

        var message = ExpiryReminderNotifier.Compose("x@example.com", digest, null);

        Assert.Equal("Påminnelse från Kvitton", message.Subject);
    }

    [Fact]
    public void An_english_profile_gets_the_message_in_english()
    {
        var digest = new ExpiryReminderDigest(
            User,
            Today,
            [Warranty("Kaffebryggare", new DateOnly(2026, 6, 20))],
            [Window(null, new DateOnly(2026, 6, 5))]);

        var message = ExpiryReminderNotifier.Compose("x@example.com", digest, "en");

        Assert.Equal("Reminder from Kvitton", message.Subject);
        Assert.Contains("Warranties expiring soon", message.Body, StringComparison.Ordinal);
        Assert.Contains("Kaffebryggare", message.Body, StringComparison.Ordinal);
        Assert.Contains("2026-06-20", message.Body, StringComparison.Ordinal);
        Assert.Contains("Return windows closing soon", message.Body, StringComparison.Ordinal);
        Assert.Contains("unknown shop", message.Body, StringComparison.Ordinal);
        Assert.DoesNotContain("okänd butik", message.Body, StringComparison.Ordinal);
    }

    [Fact]
    public void An_unsupported_language_code_falls_back_to_swedish()
    {
        var digest = new ExpiryReminderDigest(
            User,
            Today,
            [Warranty("Kaffebryggare", new DateOnly(2026, 6, 20))],
            []);

        var message = ExpiryReminderNotifier.Compose("x@example.com", digest, "de");

        Assert.Equal("Påminnelse från Kvitton", message.Subject);
    }
}
