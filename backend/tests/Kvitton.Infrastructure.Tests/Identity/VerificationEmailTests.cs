using Kvitton.Infrastructure.Identity;

namespace Kvitton.Infrastructure.Tests.Identity;

public class VerificationEmailTests
{
    private static readonly Guid UserId = Guid.Parse("6f9619ff-8b86-d011-b42d-00c04fc964ff");

    private const string RawToken = "CfDJ8Nrq+aBc/deF="; // gitleaks:allow

    [Fact]
    public void The_link_points_at_the_angular_route_with_both_parameters()
    {
        var link = EmailVerificationSender.BuildVerificationLink(
            "https://kvitton.example",
            UserId,
            "plain-token");

        Assert.Equal(
            $"https://kvitton.example/verify-email?userId={UserId}&token=plain-token",
            link);
    }

    [Fact]
    public void A_base64_token_is_escaped_so_the_link_survives_the_trip()
    {
        var link = EmailVerificationSender.BuildVerificationLink(
            "https://kvitton.example",
            UserId,
            RawToken);

        Assert.Contains("token=CfDJ8Nrq%2BaBc%2FdeF%3D", link, StringComparison.Ordinal); // gitleaks:allow
        Assert.DoesNotContain("+", link, StringComparison.Ordinal);
    }

    [Fact]
    public void An_escaped_token_survives_being_read_back_out_of_the_link()
    {
        var link = EmailVerificationSender.BuildVerificationLink(
            "https://kvitton.example",
            UserId,
            RawToken);

        var escaped = link[(link.IndexOf("&token=", StringComparison.Ordinal) + 7)..];

        Assert.Equal(RawToken, Uri.UnescapeDataString(escaped));
    }

    [Theory]
    [InlineData("https://kvitton.example/")]
    [InlineData("https://kvitton.example")]
    public void A_trailing_slash_in_the_configured_base_url_does_not_double_up(string baseUrl)
    {
        var link = EmailVerificationSender.BuildVerificationLink(baseUrl, UserId, "plain-token");

        Assert.Equal(
            $"https://kvitton.example/verify-email?userId={UserId}&token=plain-token",
            link);
    }

    [Fact]
    public void The_message_carries_the_link_and_says_how_long_it_lasts()
    {
        var message = EmailVerificationSender.Compose(
            "someone@example.com",
            "https://kvitton.example/verify-email?userId=1&token=x");

        Assert.Equal("someone@example.com", message.To);
        Assert.Equal("Bekräfta din e-postadress", message.Subject);
        Assert.Contains(
            "https://kvitton.example/verify-email?userId=1&token=x",
            message.Body,
            StringComparison.Ordinal);

        Assert.Contains("24 timmar", message.Body, StringComparison.Ordinal);
    }

    [Fact]
    public void The_message_says_that_only_uploading_is_blocked()
    {
        var message = EmailVerificationSender.Compose("someone@example.com", "https://x/y");

        Assert.Contains("uppladdning", message.Body, StringComparison.Ordinal);
    }

    [Fact]
    public void With_no_language_code_the_message_is_swedish()
    {
        var message = EmailVerificationSender.Compose("someone@example.com", "https://x/y", null);

        Assert.Equal("Bekräfta din e-postadress", message.Subject);
    }

    [Fact]
    public void An_english_profile_gets_the_message_in_english()
    {
        var message = EmailVerificationSender.Compose("someone@example.com", "https://x/y", "en");

        Assert.Equal("Confirm your email address", message.Subject);
        Assert.Contains("24 hours", message.Body, StringComparison.Ordinal);
        Assert.Contains("uploading receipts", message.Body, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("de")]
    [InlineData("")]
    public void An_unsupported_language_code_falls_back_to_swedish(string languageCode)
    {
        var message = EmailVerificationSender.Compose("someone@example.com", "https://x/y", languageCode);

        Assert.Equal("Bekräfta din e-postadress", message.Subject);
    }
}
