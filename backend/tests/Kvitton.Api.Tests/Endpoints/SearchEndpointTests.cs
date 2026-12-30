using System.Net;
using Kvitton.Api.Tests.AuthFlow;
using Kvitton.Application.Identity;
using Kvitton.Application.Search;
using Kvitton.Domain.Merchants;
using Kvitton.Domain.Receipts;

namespace Kvitton.Api.Tests.Endpoints;

public class SearchEndpointTests
{
    private const string Email = "sokare@example.com";
    private const string Password = "Str0ngPassword";

    private Guid _owner;

    [Fact]
    public async Task A_term_answers_the_three_groups_the_mockup_draws()
    {
        await using var api = await SignedInAsync();

        var clas = api.Merchants.Existing("Clas Ohlson", DateTimeOffset.UnixEpoch).Id;
        var receiptId = ReceiptId.New();

        api.Search.Merchants =
        [
            new MerchantSearchRow(clas, "Clas Ohlson", "Insjön", new DateOnly(2026, 6, 12), 742m, "SEK"),
        ];
        api.Search.Items =
        [
            new ItemSearchRow(
                receiptId,
                clas,
                "Batterier AA 4-pack",
                new DateOnly(2026, 6, 12),
                1m,
                89m,
                89m,
                "SEK"),
        ];

        using var response = await api.GetAsync("/api/search?q=batterier");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var document = await AuthApiHarness.ReadJsonAsync(response);
        var body = document.RootElement;

        Assert.Equal("batterier", body.GetProperty("query").GetString());

        var merchant = body.GetProperty("merchants").EnumerateArray().Single();
        Assert.Equal(clas.Value, merchant.GetProperty("merchantId").GetGuid());
        Assert.Equal("Clas Ohlson", merchant.GetProperty("name").GetString());
        Assert.Equal(1, merchant.GetProperty("visits").GetInt32());
        Assert.False(body.GetProperty("moreMerchants").GetBoolean());

        var item = body.GetProperty("items").EnumerateArray().Single();
        Assert.Equal(receiptId.Value, item.GetProperty("receiptId").GetGuid());
        Assert.Equal("Batterier AA 4-pack", item.GetProperty("description").GetString());
        Assert.Equal("Clas Ohlson", item.GetProperty("merchantName").GetString());
        Assert.Equal(89m, item.GetProperty("unitPrice").GetDecimal());

        Assert.Empty(body.GetProperty("receipts").EnumerateArray());
        Assert.Null(api.Search.LastWindow);
    }

    [Fact]
    public async Task A_numeric_term_also_searches_totals()
    {
        await using var api = await SignedInAsync();

        api.Search.Receipts =
        [
            new ReceiptSearchRow(
                ReceiptId.New(),
                MerchantId: null,
                ReceiptStatus.NeedsReview,
                new DateOnly(2026, 7, 27),
                742.50m,
                "SEK"),
        ];

        using var response = await api.GetAsync("/api/search?q=742");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var document = await AuthApiHarness.ReadJsonAsync(response);
        var receipt = document.RootElement.GetProperty("receipts").EnumerateArray().Single();

        Assert.Equal("NeedsReview", receipt.GetProperty("status").GetString());
        Assert.Equal(742.50m, receipt.GetProperty("total").GetDecimal());
        Assert.Equal((742m, 743m), api.Search.LastWindow);
    }

    [Theory]
    [InlineData("/api/search")]
    [InlineData("/api/search?q=")]
    [InlineData("/api/search?q=%20")]
    [InlineData("/api/search?q=a")]
    public async Task A_missing_blank_or_too_short_query_is_a_validation_failure(string url)
    {
        await using var api = await SignedInAsync();

        using var response = await api.GetAsync(url);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("validation.failed", await AuthApiHarness.ErrorCodeAsync(response));
    }

    [Fact]
    public async Task The_read_is_for_the_signed_in_account()
    {
        await using var api = await SignedInAsync();

        using var response = await api.GetAsync("/api/search?q=ica");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal((_owner, "ica"), api.Search.LastMerchantRead);
    }

    private async Task<AuthApiHarness> SignedInAsync()
    {
        var api = await AuthApiHarness.StartAsync();

        _owner = api.Accounts.Add(Email, Password, emailVerified: true, KvittonRoles.User).Id;

        (await api.LoginAsync(Email, Password)).Dispose();

        return api;
    }
}
