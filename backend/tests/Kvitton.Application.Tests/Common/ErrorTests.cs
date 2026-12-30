using Kvitton.Application.Common;

namespace Kvitton.Application.Tests.Common;

public class ErrorTests
{
    [Theory]
    [InlineData("auth.invalid_credentials")]
    [InlineData("auth.email_not_verified")]
    [InlineData("auth.account_locked")]
    [InlineData("auth.token_expired")]
    [InlineData("auth.refresh_token_reused")]
    [InlineData("auth.email_already_registered")]
    [InlineData("receipt.file_type_not_supported")]
    [InlineData("receipt.file_too_large")]
    [InlineData("receipt.file_corrupt")]
    [InlineData("receipt.duplicate_exact")]
    [InlineData("receipt.not_found")]
    [InlineData("receipt.invalid_state")]
    [InlineData("receipt.analysis_failed")]
    [InlineData("receipt.analysis_temporarily_unavailable")]
    [InlineData("receipt.awaiting_monthly_quota")]
    [InlineData("receipt.awaiting_user_quota")]
    [InlineData("quota.reservation_conflict")]
    [InlineData("quota.user_cap_reached")]
    [InlineData("admin.forbidden")]
    [InlineData("validation.failed")]
    [InlineData("rate_limit.exceeded")]
    [InlineData("internal.error")]
    public void Every_code_the_spec_lists_is_accepted(string code)
    {
        Assert.Equal(code, Error.From(code).Code);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("receipt")]
    [InlineData(".not_found")]
    [InlineData("receipt.")]
    [InlineData("receipt..not_found")]
    [InlineData("receipt.not.found")]
    [InlineData("Receipt.NotFound")]
    [InlineData("receipt.notFound")]
    [InlineData("receipt-not-found")]
    [InlineData("receipt not found")]
    [InlineData("receipt.not_found ")]
    [InlineData("receipt.not_föund")]
    public void What_the_client_could_not_switch_on_is_not_a_code(string code)
    {
        var failure = Assert.Throws<ArgumentException>(() => Error.From(code));

        Assert.Equal("code", failure.ParamName);
    }

    [Fact]
    public void No_code_is_not_a_code()
    {
        var failure = Assert.Throws<ArgumentException>(() => Error.From(null!));

        Assert.Equal("code", failure.ParamName);
    }

    [Fact]
    public void A_digit_is_part_of_a_code()
    {
        Assert.Equal("receipt.http_413", Error.From("receipt.http_413").Code);
    }

    [Fact]
    public void Two_errors_with_the_same_code_are_the_same_error()
    {
        Assert.Equal(Error.From("receipt.not_found"), Error.From("receipt.not_found"));
    }

    [Fact]
    public void Two_errors_with_different_codes_are_different_errors()
    {
        Assert.NotEqual(Error.From("receipt.not_found"), Error.From("receipt.invalid_state"));
    }

    [Fact]
    public void An_error_prints_as_its_code()
    {
        Assert.Equal("receipt.not_found", Error.From("receipt.not_found").ToString());
    }
}
