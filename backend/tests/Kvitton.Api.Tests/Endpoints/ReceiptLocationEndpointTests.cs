using System.Net;
using Kvitton.Api.Tests.AuthFlow;
using Kvitton.Application.Identity;
using Kvitton.Domain.Receipts;

namespace Kvitton.Api.Tests.Endpoints;

public class ReceiptLocationEndpointTests
{
    private const string Email = "fotograf@example.com";
    private const string Password = "Str0ngPassword";
    private const string Route = "/api/receipts/location";

    private static readonly DateTimeOffset Uploaded = new(2026, 8, 27, 9, 30, 0, TimeSpan.Zero);

    private Guid _owner;

    [Fact]
    public async Task Clearing_answers_the_count_of_receipts_it_forgot()
    {
        await using var api = await SignedInAsync();

        var located = new[] { Located(api, _owner), Located(api, _owner) };
        Bare(api, _owner);

        using var response = await api.DeleteAsync(Route);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var document = await AuthApiHarness.ReadJsonAsync(response);
        Assert.Equal(2, document.RootElement.GetProperty("cleared").GetInt32());

        Assert.All(located, receipt => Assert.Null(receipt.Latitude));
        Assert.Equal(1, api.UnitOfWork.Saves);
    }

    [Fact]
    public async Task An_account_with_no_located_receipts_gets_a_zero()
    {
        await using var api = await SignedInAsync();

        Bare(api, _owner);

        using var response = await api.DeleteAsync(Route);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var document = await AuthApiHarness.ReadJsonAsync(response);
        Assert.Equal(0, document.RootElement.GetProperty("cleared").GetInt32());
    }

    [Fact]
    public async Task Another_account_s_located_receipts_are_left_alone()
    {
        await using var api = await SignedInAsync();

        Located(api, _owner);
        var strangers = Located(api, Guid.NewGuid());

        using var response = await api.DeleteAsync(Route);

        using var document = await AuthApiHarness.ReadJsonAsync(response);
        Assert.Equal(1, document.RootElement.GetProperty("cleared").GetInt32());
        Assert.Equal(59.3293m, strangers.Latitude);
    }

    [Fact]
    public async Task A_caller_with_no_token_is_refused()
    {
        await using var api = await AuthApiHarness.StartAsync();

        using var response = await api.DeleteAsync(Route);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private static Receipt Located(AuthApiHarness api, Guid owner)
    {
        var receipt = Receipt.Upload(ReceiptId.New(), owner, Uploaded);

        receipt.RecordDeviceLocation(59.3293m, 18.0686m, Uploaded.AddSeconds(2));

        api.Receipts.Add(receipt);

        return receipt;
    }

    private static Receipt Bare(AuthApiHarness api, Guid owner)
    {
        var receipt = Receipt.Upload(ReceiptId.New(), owner, Uploaded);

        api.Receipts.Add(receipt);

        return receipt;
    }

    private async Task<AuthApiHarness> SignedInAsync()
    {
        var api = await AuthApiHarness.StartAsync();

        _owner = api.Accounts.Add(Email, Password, emailVerified: true, KvittonRoles.User).Id;

        (await api.LoginAsync(Email, Password)).Dispose();

        return api;
    }
}
