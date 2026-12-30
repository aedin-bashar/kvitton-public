using System.Net;
using Kvitton.Api.Tests.AuthFlow;
using Kvitton.Application.Identity;
using Kvitton.Application.Privacy;

namespace Kvitton.Api.Tests.Endpoints;

public class AccountEndpointTests
{
    private const string Email = "raderas@example.com";
    private const string Password = "Str0ngPassword";

    private Guid _owner;

    [Fact]
    public async Task A_signed_in_caller_erases_their_own_account_and_gets_no_content()
    {
        await using var api = await SignedInAsync();

        api.AccountEraser.Outcome = new AccountErasureOutcome(Email, ReceiptsErased: 3, ImagesErased: 2);

        using var response = await api.DeleteAsync("/api/me");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);

        Assert.Equal(_owner, Assert.Single(api.AccountEraser.Erased));
    }

    [Fact]
    public async Task A_token_that_outlived_its_account_is_refused()
    {
        await using var api = await SignedInAsync();

        api.AccountEraser.AccountGone = true;

        using var response = await api.DeleteAsync("/api/me");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("auth.invalid_credentials", await AuthApiHarness.ErrorCodeAsync(response));
    }

    [Fact]
    public async Task An_anonymous_caller_is_refused()
    {
        await using var api = await AuthApiHarness.StartAsync();

        using var response = await api.ClientWithoutCookies.SendAsync(
            new HttpRequestMessage(HttpMethod.Delete, new Uri("/api/me", UriKind.Relative)));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Empty(api.AccountEraser.Erased);
    }

    private async Task<AuthApiHarness> SignedInAsync()
    {
        var api = await AuthApiHarness.StartAsync();

        _owner = api.Accounts.Add(Email, Password, emailVerified: true, KvittonRoles.User).Id;

        (await api.LoginAsync(Email, Password)).Dispose();

        return api;
    }
}
