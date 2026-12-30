using Kvitton.Api.Endpoints;
using Kvitton.Application.Identity;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.Logging.Abstractions;

namespace Kvitton.Api.Tests.Endpoints;

public class EmailVerificationEndpointTests
{
    private static readonly Guid UserId = Guid.Parse("6f9619ff-8b86-d011-b42d-00c04fc964ff");

    private const string Token = "CfDJ8Nrq-token-from-the-link";

    private static Task<IResult> VerifyAsync(StubIdentityService identity, VerifyEmailRequest request) =>
        AuthEndpoints.VerifyEmailAsync(
            request,
            identity,
            NullLoggerFactory.Instance,
            CancellationToken.None);

    private static Task<IResult> ResendAsync(
        StubEmailVerificationSender verificationSender,
        string email) =>
        AuthEndpoints.ResendVerificationAsync(
            new ResendVerificationRequest(email),
            verificationSender,
            NullLoggerFactory.Instance,
            CancellationToken.None);

    private static string? ErrorCodeOf(Microsoft.AspNetCore.Mvc.ProblemDetails details) =>
        details.Extensions.TryGetValue("errorCode", out var code) ? code as string : null;

    [Fact]
    public async Task A_valid_token_verifies_the_address()
    {
        var identity = new StubIdentityService
        {
            ConfirmationResult = EmailConfirmationResult.Success(),
        };

        var result = await VerifyAsync(identity, new VerifyEmailRequest(UserId, Token));

        var ok = Assert.IsType<Ok<VerifyEmailResponse>>(result);

        Assert.False(ok.Value!.AlreadyVerified);

        Assert.Equal([(UserId, Token)], identity.ConfirmedTokens);
    }

    [Fact]
    public async Task Verifying_twice_is_still_a_success()
    {
        var identity = new StubIdentityService
        {
            ConfirmationResult = EmailConfirmationResult.AlreadyVerified(),
        };

        var result = await VerifyAsync(identity, new VerifyEmailRequest(UserId, Token));

        var ok = Assert.IsType<Ok<VerifyEmailResponse>>(result);

        Assert.True(ok.Value!.AlreadyVerified);
    }

    [Fact]
    public async Task An_unusable_token_is_400_with_the_spec_error_code()
    {
        var identity = new StubIdentityService
        {
            ConfirmationResult = EmailConfirmationResult.InvalidToken(),
        };

        var result = await VerifyAsync(identity, new VerifyEmailRequest(UserId, Token));

        var problem = Assert.IsType<ProblemHttpResult>(result);

        Assert.Equal(StatusCodes.Status400BadRequest, problem.StatusCode);
        Assert.Equal("auth.token_expired", ErrorCodeOf(problem.ProblemDetails));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task A_truncated_link_is_refused_without_asking_identity(string token)
    {
        var identity = new StubIdentityService();

        var result = await VerifyAsync(identity, new VerifyEmailRequest(UserId, token));

        var problem = Assert.IsType<ProblemHttpResult>(result);

        Assert.Equal(StatusCodes.Status400BadRequest, problem.StatusCode);
        Assert.Equal("auth.token_expired", ErrorCodeOf(problem.ProblemDetails));
        Assert.Empty(identity.ConfirmedTokens);
    }

    [Fact]
    public async Task A_link_with_no_user_id_is_refused_without_asking_identity()
    {
        var identity = new StubIdentityService();

        var result = await VerifyAsync(identity, new VerifyEmailRequest(Guid.Empty, Token));

        Assert.IsType<ProblemHttpResult>(result);
        Assert.Empty(identity.ConfirmedTokens);
    }

    [Fact]
    public async Task A_resend_asks_for_the_trimmed_address_and_answers_204()
    {
        var verificationSender = new StubEmailVerificationSender();

        var result = await ResendAsync(verificationSender, "  someone@example.com  ");

        Assert.IsType<NoContent>(result);
        Assert.Equal(["someone@example.com"], verificationSender.SentTo);
    }

    [Fact]
    public async Task A_resend_for_an_address_that_does_not_exist_answers_204_too()
    {
        var verificationSender = new StubEmailVerificationSender();

        var result = await ResendAsync(verificationSender, "nobody@example.com");

        Assert.IsType<NoContent>(result);
        Assert.Equal(["nobody@example.com"], verificationSender.SentTo);
    }

    [Fact]
    public async Task A_resend_answers_204_even_when_sending_throws()
    {
        var verificationSender = new StubEmailVerificationSender
        {
            Throws = new InvalidOperationException("The SMTP host refused the connection."),
        };

        var result = await ResendAsync(verificationSender, "someone@example.com");

        Assert.IsType<NoContent>(result);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task A_resend_with_no_address_answers_204_and_sends_nothing(string email)
    {
        var verificationSender = new StubEmailVerificationSender();

        var result = await ResendAsync(verificationSender, email);

        Assert.IsType<NoContent>(result);
        Assert.Empty(verificationSender.SentTo);
    }

    [Fact]
    public async Task A_cancelled_resend_does_not_report_success_as_a_warning()
    {
        var verificationSender = new StubEmailVerificationSender
        {
            Throws = new OperationCanceledException(),
        };

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            ResendAsync(verificationSender, "someone@example.com"));
    }
}
