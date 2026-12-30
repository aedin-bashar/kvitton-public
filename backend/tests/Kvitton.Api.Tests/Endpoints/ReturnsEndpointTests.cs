using System.Net;
using Kvitton.Api.Tests.AuthFlow;
using Kvitton.Application.Identity;
using Kvitton.Application.Returns;
using Kvitton.Domain.Receipts;

namespace Kvitton.Api.Tests.Endpoints;

public class ReturnsEndpointTests
{
    private const string Email = "returnisse@example.com";
    private const string Password = "Str0ngPassword";

    private Guid _owner;

    [Fact]
    public async Task The_list_answers_each_receipt_with_its_deadline_and_days_remaining()
    {
        await using var api = await SignedInAsync();

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var deadline = today.AddDays(12);

        api.OpenReturns.Rows =
        [
            new OpenReturnRow(
                ReceiptId.New(),
                "Stadium",
                deadline.AddDays(-30),
                899.00m,
                "SEK",
                deadline),
        ];

        using var response = await api.GetAsync("/api/returns/open");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var document = await AuthApiHarness.ReadJsonAsync(response);
        var row = document.RootElement.EnumerateArray().Single();

        Assert.Equal("Stadium", row.GetProperty("merchantName").GetString());
        Assert.Equal(deadline, row.GetProperty("returnDeadline").AsDateOnly());
        Assert.Equal(deadline.AddDays(-30), row.GetProperty("purchaseDate").AsDateOnly());
        Assert.Equal(899.00m, row.GetProperty("totalAmount").GetDecimal());
        Assert.Equal("SEK", row.GetProperty("currencyCode").GetString());
        Assert.Equal(12, row.GetProperty("daysRemaining").GetInt32());
    }

    [Fact]
    public async Task The_read_is_scoped_to_the_signed_in_caller()
    {
        await using var api = await SignedInAsync();

        using var response = await api.GetAsync("/api/returns/open");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(_owner, api.OpenReturns.LastRead?.UserId);
    }

    [Fact]
    public async Task A_caller_with_nothing_returnable_gets_an_empty_array()
    {
        await using var api = await SignedInAsync();

        using var response = await api.GetAsync("/api/returns/open");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var document = await AuthApiHarness.ReadJsonAsync(response);
        Assert.Empty(document.RootElement.EnumerateArray());
    }

    [Fact]
    public async Task An_anonymous_caller_is_refused()
    {
        await using var api = await AuthApiHarness.StartAsync();

        using var response = await api.GetAsync("/api/returns/open");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private async Task<AuthApiHarness> SignedInAsync()
    {
        var api = await AuthApiHarness.StartAsync();

        _owner = api.Accounts.Add(Email, Password, emailVerified: true, KvittonRoles.User).Id;

        (await api.LoginAsync(Email, Password)).Dispose();

        return api;
    }
}
