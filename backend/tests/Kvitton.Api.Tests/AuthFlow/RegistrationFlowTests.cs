using System.Net;

namespace Kvitton.Api.Tests.AuthFlow;

public class RegistrationFlowTests
{
    private const string Email = "nyanvandare@example.com";
    private const string Password = "Str0ngPassword";

    [Fact]
    public async Task A_new_account_is_created_and_told_its_own_id()
    {
        await using var api = await AuthApiHarness.StartAsync();

        using var response = await api.PostAsync(
            "/api/auth/register",
            new { email = Email, password = Password });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        using var document = await AuthApiHarness.ReadJsonAsync(response);

        Assert.Equal(Email, document.RootElement.GetProperty("email").GetString());

        var userId = document.RootElement.GetProperty("userId").GetGuid();

        Assert.NotEqual(Guid.Empty, userId);
        Assert.Equal(userId, api.Accounts.Find(Email)?.Id);

        Assert.Null(response.Headers.Location);
    }

    [Fact]
    public async Task Registration_grants_the_user_role_and_sends_a_verification_link()
    {
        await using var api = await AuthApiHarness.StartAsync();

        await api.RegisterAsync(Email, Password);

        Assert.Equal(["User"], api.Accounts.Find(Email)!.Roles);
        Assert.Equal([Email], api.VerificationEmails.RequestedFor);
        Assert.NotNull(api.VerificationEmails.LatestLinkFor(Email));
    }

    [Fact]
    public async Task A_second_registration_of_the_same_address_is_a_conflict()
    {
        await using var api = await AuthApiHarness.StartAsync();

        await api.RegisterAsync(Email, Password);

        using var response = await api.PostAsync(
            "/api/auth/register",
            new { email = Email, password = Password });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("auth.email_already_registered", await AuthApiHarness.ErrorCodeAsync(response));
    }

    [Fact]
    public async Task A_password_the_policy_refuses_comes_back_with_the_reasons()
    {
        await using var api = await AuthApiHarness.StartAsync();

        using var response = await api.PostAsync(
            "/api/auth/register",
            new { email = Email, password = "kort" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("validation.failed", await AuthApiHarness.ErrorCodeAsync(response));

        using var document = await AuthApiHarness.ReadJsonAsync(response);

        Assert.NotEmpty(document.RootElement.GetProperty("errors").GetProperty("password").EnumerateArray());

        Assert.Null(api.Accounts.Find(Email));
    }

    [Theory]
    [InlineData("", Password)]
    [InlineData(Email, "")]
    [InlineData("   ", "   ")]
    public async Task A_missing_field_is_a_validation_problem_and_creates_nothing(
        string email,
        string password)
    {
        await using var api = await AuthApiHarness.StartAsync();

        using var response = await api.PostAsync("/api/auth/register", new { email, password });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("validation.failed", await AuthApiHarness.ErrorCodeAsync(response));

        Assert.Empty(api.Identity.RegisteredEmails);
    }

    [Fact]
    public async Task A_mail_server_that_is_down_does_not_undo_the_registration()
    {
        await using var api = await AuthApiHarness.StartAsync();

        api.VerificationEmails.Throws = new InvalidOperationException("The relay refused the connection.");

        using var response = await api.PostAsync(
            "/api/auth/register",
            new { email = Email, password = Password });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.NotNull(api.Accounts.Find(Email));
    }

    [Fact]
    public async Task A_verification_link_verifies_the_address_once_and_is_friendly_the_second_time()
    {
        await using var api = await AuthApiHarness.StartAsync();

        await api.RegisterAsync(Email, Password);

        var link = api.VerificationEmails.LatestLinkFor(Email)!.Value;

        Assert.False(api.Accounts.Find(Email)!.EmailVerified);

        using (var first = await api.PostAsync(
            "/api/auth/verify-email",
            new { userId = link.UserId, token = link.Token }))
        {
            Assert.Equal(HttpStatusCode.OK, first.StatusCode);

            using var document = await AuthApiHarness.ReadJsonAsync(first);

            Assert.False(document.RootElement.GetProperty("alreadyVerified").GetBoolean());
        }

        Assert.True(api.Accounts.Find(Email)!.EmailVerified);

        using var second = await api.PostAsync(
            "/api/auth/verify-email",
            new { userId = link.UserId, token = link.Token });

        Assert.Equal(HttpStatusCode.OK, second.StatusCode);

        using var repeated = await AuthApiHarness.ReadJsonAsync(second);

        Assert.True(repeated.RootElement.GetProperty("alreadyVerified").GetBoolean());
    }

    [Fact]
    public async Task Every_unusable_verification_token_gets_the_same_answer()
    {
        await using var api = await AuthApiHarness.StartAsync();

        await api.RegisterAsync(Email, Password);
        var mine = api.VerificationEmails.LatestLinkFor(Email)!.Value;

        await api.RegisterAsync("nagon.annan@example.com", Password);
        var theirs = api.VerificationEmails.LatestLinkFor("nagon.annan@example.com")!.Value;

        var unusable = new object[]
        {
            new { userId = mine.UserId, token = "junk" },
            new { userId = mine.UserId, token = "" },
            new { userId = Guid.NewGuid(), token = mine.Token },

            new { userId = mine.UserId, token = theirs.Token },
        };

        foreach (var body in unusable)
        {
            using var response = await api.PostAsync("/api/auth/verify-email", body);

            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

            Assert.Equal("auth.token_expired", await AuthApiHarness.ErrorCodeAsync(response));
        }

        Assert.False(api.Accounts.Find(Email)!.EmailVerified);
    }

    [Theory]
    [InlineData(Email)]
    [InlineData("okand.adress@example.com")]
    [InlineData("")]
    public async Task Resending_a_verification_link_answers_identically_whatever_the_address(string email)
    {
        await using var api = await AuthApiHarness.StartAsync();

        await api.RegisterAsync(Email, Password);

        using var response = await api.PostAsync("/api/auth/resend-verification", new { email });

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Empty(await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task A_resent_link_works_and_does_not_kill_the_first_one()
    {
        await using var api = await AuthApiHarness.StartAsync();

        await api.RegisterAsync(Email, Password);

        var first = api.VerificationEmails.LatestLinkFor(Email)!.Value;

        (await api.PostAsync("/api/auth/resend-verification", new { email = Email })).Dispose();

        var second = api.VerificationEmails.LatestLinkFor(Email)!.Value;

        Assert.Equal(2, api.VerificationEmails.Links.Count);

        using var response = await api.PostAsync(
            "/api/auth/verify-email",
            new { userId = first.UserId, token = first.Token });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(first.Token, second.Token);
    }
}
