using System.Net;

namespace Kvitton.Api.Tests.AuthFlow;

public class PasswordResetFlowTests
{
    private const string Email = "glomt@example.com";
    private const string OldPassword = "Str0ngPassword";
    private const string NewPassword = "N1ttonHundraTjugo"; // gitleaks:allow

    [Theory]
    [InlineData(Email)]
    [InlineData("ingen.har.denna@example.com")]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Forgot_password_answers_identically_whatever_the_address(string email)
    {
        await using var api = await AuthApiHarness.StartAsync();

        await api.RegisterAsync(Email, OldPassword);

        using var response = await api.PostAsync("/api/auth/forgot-password", new { email });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Empty(await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task A_mail_server_that_throws_is_still_a_200()
    {
        await using var api = await AuthApiHarness.StartAsync();

        await api.RegisterAsync(Email, OldPassword);

        api.ResetEmails.Throws = new InvalidOperationException("The relay refused the connection.");

        using var response = await api.PostAsync("/api/auth/forgot-password", new { email = Email });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task A_reset_link_sets_the_new_password_and_refuses_the_old_one()
    {
        await using var api = await AuthApiHarness.StartAsync();

        await api.RegisterAsync(Email, OldPassword);

        (await api.PostAsync("/api/auth/forgot-password", new { email = Email })).Dispose();

        var link = api.ResetEmails.LatestLinkFor(Email)!.Value;

        using (var reset = await api.PostAsync(
            "/api/auth/reset-password",
            new { userId = link.UserId, token = link.Token, newPassword = NewPassword }))
        {
            Assert.Equal(HttpStatusCode.OK, reset.StatusCode);

            Assert.Empty(await reset.Content.ReadAsStringAsync());
        }

        using var withOld = await api.PostAsync(
            "/api/auth/login",
            new { email = Email, password = OldPassword });

        Assert.Equal(HttpStatusCode.Unauthorized, withOld.StatusCode);

        using var withNew = await api.PostAsync(
            "/api/auth/login",
            new { email = Email, password = NewPassword });

        Assert.Equal(HttpStatusCode.OK, withNew.StatusCode);
    }

    [Fact]
    public async Task Spending_a_link_kills_it_and_every_older_one_for_that_account()
    {
        await using var api = await AuthApiHarness.StartAsync();

        await api.RegisterAsync(Email, OldPassword);

        (await api.PostAsync("/api/auth/forgot-password", new { email = Email })).Dispose();
        var older = api.ResetEmails.LatestLinkFor(Email)!.Value;

        (await api.PostAsync("/api/auth/forgot-password", new { email = Email })).Dispose();
        var newer = api.ResetEmails.LatestLinkFor(Email)!.Value;

        (await api.PostAsync(
            "/api/auth/reset-password",
            new { userId = newer.UserId, token = newer.Token, newPassword = NewPassword }))
            .Dispose();

        using (var again = await api.PostAsync(
            "/api/auth/reset-password",
            new { userId = newer.UserId, token = newer.Token, newPassword = "AnnatL0senord" }))
        {
            Assert.Equal(HttpStatusCode.BadRequest, again.StatusCode);
            Assert.Equal("auth.token_expired", await AuthApiHarness.ErrorCodeAsync(again));
        }

        using var stale = await api.PostAsync(
            "/api/auth/reset-password",
            new { userId = older.UserId, token = older.Token, newPassword = "AnnatL0senord" });

        Assert.Equal(HttpStatusCode.BadRequest, stale.StatusCode);
        Assert.Equal("auth.token_expired", await AuthApiHarness.ErrorCodeAsync(stale));
    }

    [Fact]
    public async Task A_password_the_policy_refuses_leaves_the_link_usable()
    {
        await using var api = await AuthApiHarness.StartAsync();

        await api.RegisterAsync(Email, OldPassword);

        (await api.PostAsync("/api/auth/forgot-password", new { email = Email })).Dispose();

        var link = api.ResetEmails.LatestLinkFor(Email)!.Value;

        using (var refused = await api.PostAsync(
            "/api/auth/reset-password",
            new { userId = link.UserId, token = link.Token, newPassword = "kort" }))
        {
            Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);

            Assert.Equal("validation.failed", await AuthApiHarness.ErrorCodeAsync(refused));
        }

        using var accepted = await api.PostAsync(
            "/api/auth/reset-password",
            new { userId = link.UserId, token = link.Token, newPassword = NewPassword });

        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
    }

    [Fact]
    public async Task Every_unusable_reset_token_gets_the_same_answer()
    {
        await using var api = await AuthApiHarness.StartAsync();

        await api.RegisterAsync(Email, OldPassword);
        (await api.PostAsync("/api/auth/forgot-password", new { email = Email })).Dispose();
        var mine = api.ResetEmails.LatestLinkFor(Email)!.Value;

        await api.RegisterAsync("nagon.annan@example.com", OldPassword);
        (await api.PostAsync("/api/auth/forgot-password", new { email = "nagon.annan@example.com" }))
            .Dispose();
        var theirs = api.ResetEmails.LatestLinkFor("nagon.annan@example.com")!.Value;

        var unusable = new object[]
        {
            new { userId = mine.UserId, token = "junk", newPassword = NewPassword },
            new { userId = mine.UserId, token = "", newPassword = NewPassword },
            new { userId = Guid.NewGuid(), token = mine.Token, newPassword = NewPassword },
            new { userId = mine.UserId, token = theirs.Token, newPassword = NewPassword },
        };

        foreach (var body in unusable)
        {
            using var response = await api.PostAsync("/api/auth/reset-password", body);

            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Equal("auth.token_expired", await AuthApiHarness.ErrorCodeAsync(response));
        }

        using var login = await api.PostAsync(
            "/api/auth/login",
            new { email = Email, password = OldPassword });

        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
    }

    [Fact]
    public async Task A_missing_new_password_is_a_validation_problem_not_a_dead_link()
    {
        await using var api = await AuthApiHarness.StartAsync();

        await api.RegisterAsync(Email, OldPassword);
        (await api.PostAsync("/api/auth/forgot-password", new { email = Email })).Dispose();
        var link = api.ResetEmails.LatestLinkFor(Email)!.Value;

        using var response = await api.PostAsync(
            "/api/auth/reset-password",
            new { userId = link.UserId, token = link.Token, newPassword = "" });

        Assert.Equal("validation.failed", await AuthApiHarness.ErrorCodeAsync(response));
    }

    [Fact]
    public async Task A_reset_signs_every_device_out()
    {
        await using var api = await AuthApiHarness.StartAsync();

        var userId = await api.RegisterAsync(Email, OldPassword);

        (await api.LoginAsync(Email, OldPassword)).Dispose();
        var phone = api.RefreshCookie!;

        (await api.LoginAsync(Email, OldPassword)).Dispose();
        var laptop = api.RefreshCookie!;

        Assert.Equal(2, api.RefreshTokens.LiveSessionCount(userId));

        (await api.PostAsync("/api/auth/forgot-password", new { email = Email })).Dispose();
        var link = api.ResetEmails.LatestLinkFor(Email)!.Value;

        using var reset = await api.PostAsync(
            "/api/auth/reset-password",
            new { userId = link.UserId, token = link.Token, newPassword = NewPassword });

        Assert.Equal(HttpStatusCode.OK, reset.StatusCode);

        Assert.Equal(0, api.RefreshTokens.LiveSessionCount(userId));

        foreach (var cookie in new[] { phone, laptop })
        {
            using var request = new HttpRequestMessage(
                HttpMethod.Post,
                new Uri("/api/auth/refresh", UriKind.Relative));

            request.Headers.Add("Cookie", $"{AuthApiHarness.RefreshCookieName}={cookie}");

            using var response = await api.ClientWithoutCookies.SendAsync(request);

            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }

        Assert.Null(api.RefreshCookie);
    }

    [Fact]
    public async Task A_locked_out_account_can_reset_and_sign_in_immediately()
    {
        await using var api = await AuthApiHarness.StartAsync();

        await api.RegisterAsync(Email, OldPassword);

        for (var attempt = 0; attempt < FakeAccountDirectory.MaxFailedAttempts; attempt++)
        {
            (await api.PostAsync("/api/auth/login", new { email = Email, password = "Wr0ngPassword" }))
                .Dispose();
        }

        using (var locked = await api.PostAsync(
            "/api/auth/login",
            new { email = Email, password = OldPassword }))
        {
            Assert.Equal("auth.account_locked", await AuthApiHarness.ErrorCodeAsync(locked));
        }

        (await api.PostAsync("/api/auth/forgot-password", new { email = Email })).Dispose();
        var link = api.ResetEmails.LatestLinkFor(Email)!.Value;

        (await api.PostAsync(
            "/api/auth/reset-password",
            new { userId = link.UserId, token = link.Token, newPassword = NewPassword }))
            .Dispose();

        using var login = await api.PostAsync(
            "/api/auth/login",
            new { email = Email, password = NewPassword });

        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
    }

    [Fact]
    public async Task A_reset_also_voids_a_pending_verification_link()
    {
        await using var api = await AuthApiHarness.StartAsync();

        await api.RegisterAsync(Email, OldPassword);

        var verification = api.VerificationEmails.LatestLinkFor(Email)!.Value;

        (await api.PostAsync("/api/auth/forgot-password", new { email = Email })).Dispose();
        var reset = api.ResetEmails.LatestLinkFor(Email)!.Value;

        (await api.PostAsync(
            "/api/auth/reset-password",
            new { userId = reset.UserId, token = reset.Token, newPassword = NewPassword }))
            .Dispose();

        using var response = await api.PostAsync(
            "/api/auth/verify-email",
            new { userId = verification.UserId, token = verification.Token });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("auth.token_expired", await AuthApiHarness.ErrorCodeAsync(response));
        Assert.False(api.Accounts.Find(Email)!.EmailVerified);
    }
}
