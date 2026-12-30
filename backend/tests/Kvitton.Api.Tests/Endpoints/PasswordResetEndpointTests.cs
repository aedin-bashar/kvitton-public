using Kvitton.Api.Endpoints;
using Kvitton.Application.Identity;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.Logging.Abstractions;

namespace Kvitton.Api.Tests.Endpoints;

public class PasswordResetEndpointTests
{
    private static readonly Guid UserId = Guid.Parse("6f9619ff-8b86-d011-b42d-00c04fc964ff");

    private const string Token = "CfDJ8Nrq-token-from-the-link";

    private const string NewPassword = "Kvitton2026abc"; // gitleaks:allow

    private static Task<IResult> ForgotAsync(StubPasswordResetSender resetSender, string email) =>
        AuthEndpoints.ForgotPasswordAsync(
            new ForgotPasswordRequest(email),
            resetSender,
            NullLoggerFactory.Instance,
            CancellationToken.None);

    private static Task<IResult> ResetAsync(
        StubIdentityService identity,
        StubRefreshTokenService refreshTokens,
        ResetPasswordRequest request,
        HttpContext? httpContext = null) =>
        AuthEndpoints.ResetPasswordAsync(
            request,
            identity,
            refreshTokens,
            httpContext ?? new DefaultHttpContext(),
            NullLoggerFactory.Instance,
            CancellationToken.None);

    private static string? ErrorCodeOf(Microsoft.AspNetCore.Mvc.ProblemDetails details) =>
        details.Extensions.TryGetValue("errorCode", out var code) ? code as string : null;

    [Fact]
    public async Task Forgetting_a_password_sends_a_link_to_the_trimmed_address()
    {
        var resetSender = new StubPasswordResetSender();

        var result = await ForgotAsync(resetSender, "  Someone@Example.com  ");

        Assert.IsType<Ok>(result);

        Assert.Equal(["Someone@Example.com"], resetSender.SentTo);
    }

    [Fact]
    public async Task An_unknown_address_gets_the_same_answer_as_a_known_one()
    {
        var resetSender = new StubPasswordResetSender();

        var result = await ForgotAsync(resetSender, "nobody@example.com");

        Assert.IsType<Ok>(result);
    }

    [Fact]
    public async Task A_broken_mail_server_is_still_a_200()
    {
        var resetSender = new StubPasswordResetSender
        {
            Throws = new InvalidOperationException("SMTP is down."),
        };

        var result = await ForgotAsync(resetSender, "someone@example.com");

        Assert.IsType<Ok>(result);
    }

    [Fact]
    public async Task An_empty_address_is_a_200_and_sends_nothing()
    {
        var resetSender = new StubPasswordResetSender();

        var result = await ForgotAsync(resetSender, "   ");

        Assert.IsType<Ok>(result);
        Assert.Empty(resetSender.SentTo);
    }

    [Fact]
    public async Task A_cancelled_forgot_password_request_propagates()
    {
        var resetSender = new StubPasswordResetSender();

        using var cancellation = new CancellationTokenSource();

        await cancellation.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            AuthEndpoints.ForgotPasswordAsync(
                new ForgotPasswordRequest("someone@example.com"),
                resetSender,
                NullLoggerFactory.Instance,
                cancellation.Token));
    }

    [Fact]
    public async Task A_valid_token_resets_the_password()
    {
        var identity = new StubIdentityService { ResetResult = PasswordResetResult.Success() };
        var refreshTokens = new StubRefreshTokenService();

        var result = await ResetAsync(
            identity,
            refreshTokens,
            new ResetPasswordRequest(UserId, Token, NewPassword));

        Assert.IsType<Ok>(result);

        Assert.Equal([(UserId, Token, NewPassword)], identity.ResetAttempts);
    }

    [Fact]
    public async Task A_successful_reset_ends_every_session()
    {
        var identity = new StubIdentityService { ResetResult = PasswordResetResult.Success() };
        var refreshTokens = new StubRefreshTokenService { RevokeAllCount = 3 };

        await ResetAsync(identity, refreshTokens, new ResetPasswordRequest(UserId, Token, NewPassword));

        Assert.Equal([UserId], refreshTokens.RevokedAllFor);
    }

    [Fact]
    public async Task A_successful_reset_clears_the_refresh_cookie()
    {
        var identity = new StubIdentityService { ResetResult = PasswordResetResult.Success() };
        var httpContext = new DefaultHttpContext();

        await ResetAsync(
            identity,
            new StubRefreshTokenService(),
            new ResetPasswordRequest(UserId, Token, NewPassword),
            httpContext);

        var setCookie = Assert.Single(httpContext.Response.Headers.SetCookie!);

        Assert.Contains(RefreshTokenCookie.Name, setCookie, StringComparison.Ordinal);
        Assert.Contains("expires=Thu, 01 Jan 1970", setCookie, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task An_unusable_token_is_a_400_and_ends_no_sessions()
    {
        var identity = new StubIdentityService { ResetResult = PasswordResetResult.InvalidToken() };
        var refreshTokens = new StubRefreshTokenService();

        var result = await ResetAsync(
            identity,
            refreshTokens,
            new ResetPasswordRequest(UserId, Token, NewPassword));

        var problem = Assert.IsType<ProblemHttpResult>(result);

        Assert.Equal(StatusCodes.Status400BadRequest, problem.StatusCode);
        Assert.Equal("auth.token_expired", ErrorCodeOf(problem.ProblemDetails));

        Assert.Empty(refreshTokens.RevokedAllFor);
    }

    [Fact]
    public async Task A_refused_password_leaves_the_link_usable()
    {
        var identity = new StubIdentityService
        {
            ResetResult = PasswordResetResult.Rejected(["Passwords must be at least 10 characters."]),
        };

        var refreshTokens = new StubRefreshTokenService();

        var result = await ResetAsync(
            identity,
            refreshTokens,
            new ResetPasswordRequest(UserId, Token, "short"));

        var problem = Assert.IsType<ValidationProblem>(result);

        Assert.Equal(StatusCodes.Status400BadRequest, problem.StatusCode);
        Assert.Equal("validation.failed", ErrorCodeOf(problem.ProblemDetails));

        Assert.Empty(refreshTokens.RevokedAllFor);
    }

    [Fact]
    public async Task The_policy_reasons_reach_the_client()
    {
        var identity = new StubIdentityService
        {
            ResetResult = PasswordResetResult.Rejected(["Passwords must have at least one digit."]),
        };

        var result = await ResetAsync(
            identity,
            new StubRefreshTokenService(),
            new ResetPasswordRequest(UserId, Token, "nodigitshere"));

        var problem = Assert.IsType<ValidationProblem>(result);

        Assert.Equal(
            ["Passwords must have at least one digit."],
            problem.ProblemDetails.Errors["newPassword"]);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task A_truncated_link_is_refused_without_asking_identity(string token)
    {
        var identity = new StubIdentityService();

        var result = await ResetAsync(
            identity,
            new StubRefreshTokenService(),
            new ResetPasswordRequest(UserId, token, NewPassword));

        var problem = Assert.IsType<ProblemHttpResult>(result);

        Assert.Equal(StatusCodes.Status400BadRequest, problem.StatusCode);
        Assert.Equal("auth.token_expired", ErrorCodeOf(problem.ProblemDetails));
        Assert.Empty(identity.ResetAttempts);
    }

    [Fact]
    public async Task An_empty_user_id_is_refused_without_asking_identity()
    {
        var identity = new StubIdentityService();

        var result = await ResetAsync(
            identity,
            new StubRefreshTokenService(),
            new ResetPasswordRequest(Guid.Empty, Token, NewPassword));

        var problem = Assert.IsType<ProblemHttpResult>(result);

        Assert.Equal("auth.token_expired", ErrorCodeOf(problem.ProblemDetails));
        Assert.Empty(identity.ResetAttempts);
    }

    [Fact]
    public async Task A_missing_new_password_is_a_validation_problem_not_a_dead_link()
    {
        var identity = new StubIdentityService();

        var result = await ResetAsync(
            identity,
            new StubRefreshTokenService(),
            new ResetPasswordRequest(UserId, Token, "  "));

        var problem = Assert.IsType<ValidationProblem>(result);

        Assert.Equal(StatusCodes.Status400BadRequest, problem.StatusCode);
        Assert.Equal("validation.failed", ErrorCodeOf(problem.ProblemDetails));
        Assert.Empty(identity.ResetAttempts);
    }
}
