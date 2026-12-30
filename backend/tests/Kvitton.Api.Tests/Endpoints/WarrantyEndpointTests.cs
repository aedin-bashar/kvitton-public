using System.Net;
using System.Text.Json;
using Kvitton.Api.Tests.AuthFlow;
using Kvitton.Application.Identity;
using Kvitton.Domain.Receipts;
using Kvitton.Domain.Warranties;

namespace Kvitton.Api.Tests.Endpoints;

public class WarrantyEndpointTests
{
    private const string Email = "garantinisse@example.com";
    private const string Password = "Str0ngPassword";

    private static readonly DateTimeOffset Uploaded = new(2026, 1, 20, 9, 0, 0, TimeSpan.Zero);

    private Guid _owner;

    [Fact]
    public async Task The_list_answers_each_warranty_with_its_days_left_and_expired_flag()
    {
        await using var api = await SignedInAsync();

        var bought = DateOnly.FromDateTime(DateTime.UtcNow).AddYears(-1);

        api.Warranties.Warranties.Add(WarrantyTracking.Create(
            WarrantyTrackingId.New(), _owner, ReceiptId.New(), null,
            "Kaffebryggare", 24, bought, "kvitto i lådan"));

        using var response = await api.GetAsync("/api/warranties");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var document = await AuthApiHarness.ReadJsonAsync(response);
        var row = document.RootElement.EnumerateArray().Single();

        Assert.Equal("Kaffebryggare", row.GetProperty("productName").GetString());
        Assert.Equal(24, row.GetProperty("warrantyMonths").GetInt32());
        Assert.Equal(bought.AddMonths(24), row.GetProperty("expiresOn").AsDateOnly());
        Assert.False(row.GetProperty("hasExpired").GetBoolean());
        Assert.True(row.GetProperty("daysUntilExpiry").GetInt32() > 0);
    }

    [Fact]
    public async Task Creating_a_warranty_answers_201_with_a_location_and_the_new_row()
    {
        await using var api = await SignedInAsync();

        var receipt = ReviewedReceipt(api, new DateOnly(2026, 1, 15));

        using var response = await api.PostAsync("/api/warranties", new
        {
            receiptId = receipt.Id.Value,
            productName = "Kaffebryggare",
            warrantyMonths = 24,
        });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        using var document = await AuthApiHarness.ReadJsonAsync(response);
        var id = document.RootElement.GetProperty("id").GetGuid();

        Assert.Equal($"/api/warranties/{id}", response.Headers.Location?.ToString());
        Assert.Equal(new DateOnly(2026, 1, 15), document.RootElement.GetProperty("purchaseDate").AsDateOnly());
        Assert.Equal(new DateOnly(2028, 1, 15), document.RootElement.GetProperty("expiresOn").AsDateOnly());

        var staged = Assert.Single(api.Warranties.Warranties);
        Assert.Equal(_owner, staged.UserId);
    }

    [Fact]
    public async Task Creating_against_a_receipt_that_is_not_the_callers_is_404_receipt_not_found()
    {
        await using var api = await SignedInAsync();

        using var response = await api.PostAsync("/api/warranties", new
        {
            receiptId = Guid.NewGuid(),
            productName = "Kaffebryggare",
            warrantyMonths = 24,
        });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("receipt.not_found", await AuthApiHarness.ErrorCodeAsync(response));
        Assert.Empty(api.Warranties.Warranties);
    }

    [Fact]
    public async Task A_body_with_no_receipt_id_is_a_validation_failure()
    {
        await using var api = await SignedInAsync();

        using var response = await api.PostAsync("/api/warranties", new
        {
            productName = "Kaffebryggare",
            warrantyMonths = 24,
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("validation.failed", await AuthApiHarness.ErrorCodeAsync(response));
    }

    [Fact]
    public async Task A_length_that_is_not_positive_is_a_validation_failure()
    {
        await using var api = await SignedInAsync();

        var receipt = ReviewedReceipt(api, new DateOnly(2026, 1, 15));

        using var response = await api.PostAsync("/api/warranties", new
        {
            receiptId = receipt.Id.Value,
            productName = "Kaffebryggare",
            warrantyMonths = 0,
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("validation.failed", await AuthApiHarness.ErrorCodeAsync(response));
    }

    [Fact]
    public async Task Editing_a_warranty_answers_200_with_the_updated_row()
    {
        await using var api = await SignedInAsync();

        var mine = WarrantyTracking.Create(
            WarrantyTrackingId.New(), _owner, ReceiptId.New(), null,
            "Kaffebryggare", 24, new DateOnly(2026, 1, 15), null);
        api.Warranties.Warranties.Add(mine);

        using var response = await api.PutAsync($"/api/warranties/{mine.Id.Value}", new
        {
            productName = "Espressomaskin",
            warrantyMonths = 36,
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var document = await AuthApiHarness.ReadJsonAsync(response);
        Assert.Equal("Espressomaskin", document.RootElement.GetProperty("productName").GetString());
        Assert.Equal(new DateOnly(2029, 1, 15), document.RootElement.GetProperty("expiresOn").AsDateOnly());
    }

    [Fact]
    public async Task Editing_a_warranty_that_is_not_the_callers_is_a_404()
    {
        await using var api = await SignedInAsync();

        var theirs = WarrantyTracking.Create(
            WarrantyTrackingId.New(), Guid.NewGuid(), ReceiptId.New(), null,
            "Stol", 12, new DateOnly(2026, 1, 1), null);
        api.Warranties.Warranties.Add(theirs);

        foreach (var id in new[] { theirs.Id.Value, Guid.NewGuid() })
        {
            using var response = await api.PutAsync($"/api/warranties/{id}", new
            {
                productName = "Stol",
                warrantyMonths = 12,
            });

            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
            Assert.Equal("warranty.not_found", await AuthApiHarness.ErrorCodeAsync(response));
        }
    }

    [Fact]
    public async Task Deleting_a_warranty_answers_204_and_is_idempotent()
    {
        await using var api = await SignedInAsync();

        var mine = WarrantyTracking.Create(
            WarrantyTrackingId.New(), _owner, ReceiptId.New(), null,
            "Stol", 12, new DateOnly(2026, 1, 1), null);
        api.Warranties.Warranties.Add(mine);

        using var first = await api.DeleteAsync($"/api/warranties/{mine.Id.Value}");
        Assert.Equal(HttpStatusCode.NoContent, first.StatusCode);
        Assert.Single(api.Warranties.Removed);

        using var again = await api.DeleteAsync($"/api/warranties/{mine.Id.Value}");
        Assert.Equal(HttpStatusCode.NoContent, again.StatusCode);
    }

    [Fact]
    public async Task An_anonymous_caller_is_refused_every_route()
    {
        await using var api = await AuthApiHarness.StartAsync();

        using var list = await api.GetAsync("/api/warranties");
        using var create = await api.PostAsync("/api/warranties", new { productName = "x" });
        using var edit = await api.PutAsync($"/api/warranties/{Guid.NewGuid()}", new { productName = "x" });
        using var remove = await api.DeleteAsync($"/api/warranties/{Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.Unauthorized, list.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, create.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, edit.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, remove.StatusCode);
    }

    private Receipt ReviewedReceipt(AuthApiHarness api, DateOnly transactionDate)
    {
        var receipt = Receipt.Upload(ReceiptId.New(), _owner, Uploaded);
        receipt.Queue(Uploaded.AddSeconds(1));
        receipt.BeginProcessing(Uploaded.AddSeconds(11));
        receipt.RecordExtraction(
            new ReceiptReading
            {
                Merchant = ExtractedField<MerchantName>.Extracted(MerchantName.From("ELGIGANTEN"), 0.98m),
                TransactionDate = ExtractedField<DateOnly>.Extracted(transactionDate, 0.95m),
            },
            Uploaded.AddSeconds(12));
        receipt.CompleteExtraction(Uploaded.AddSeconds(14));
        receipt.Confirm(Uploaded.AddMinutes(3));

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

internal static class WarrantyEndpointTestExtensions
{
    public static DateOnly AsDateOnly(this JsonElement element) =>
        DateOnly.Parse(element.GetString()!, System.Globalization.CultureInfo.InvariantCulture);
}
