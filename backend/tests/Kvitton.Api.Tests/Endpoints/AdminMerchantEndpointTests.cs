using System.Net;
using Kvitton.Api.Tests.AuthFlow;
using Kvitton.Application.Admin;
using Kvitton.Application.Identity;
using Kvitton.Domain.Merchants;
using Kvitton.Domain.Receipts;

namespace Kvitton.Api.Tests.Endpoints;

public class AdminMerchantEndpointTests
{
    private const string AdminEmail = "chefen@example.com";
    private const string UserEmail = "vanlig@example.com";
    private const string Password = "Str0ngPassword";

    private static readonly DateTimeOffset Now = new(2026, 9, 21, 9, 30, 0, TimeSpan.Zero);

    [Fact]
    public async Task An_admin_gets_a_page_and_the_filter_and_search_are_carried_through()
    {
        await using var api = await SignedInAsync(KvittonRoles.Admin);

        var shop = Merchant.FirstSeen(MerchantName.From("ICA Maxi Sickla"), Now.AddYears(-1));
        api.AdminMerchants.Page = new AdminMerchantPage(
            [
                new AdminMerchantRow(
                    shop.Id, "ICA Maxi Sickla", "ica maxi sickla",
                    "Uddvägen 2", "131 54", "Nacka", "SE",
                    MerchantGeocodeStatus.Failed, null, null, null, null,
                    Now.AddYears(-1), ReceiptCount: 9),
            ],
            1);

        using var response = await api.GetAsync(
            "/api/admin/merchants?geocoding=failed&search=ica&page=2&pageSize=10");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var document = await AuthApiHarness.ReadJsonAsync(response);
        var body = document.RootElement;

        Assert.Equal(2, body.GetProperty("page").GetInt32());
        Assert.Equal(1, body.GetProperty("totalCount").GetInt32());

        var row = body.GetProperty("merchants")[0];
        Assert.Equal("ICA Maxi Sickla", row.GetProperty("canonicalName").GetString());
        Assert.Equal("Failed", row.GetProperty("geocodeStatus").GetString());
        Assert.Equal(9, row.GetProperty("receiptCount").GetInt32());

        var criteria = api.AdminMerchants.LastList!;
        Assert.Equal(AdminMerchantFilter.GeocodingFailures, criteria.Filter);
        Assert.Equal("ica", criteria.Search);
        Assert.Equal(10, criteria.Skip);
    }

    [Fact]
    public async Task A_query_string_that_is_not_a_merchant_search_is_rejected()
    {
        await using var api = await SignedInAsync(KvittonRoles.Admin);

        using var response = await api.GetAsync("/api/admin/merchants?geocoding=sometimes");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("validation.failed", await AuthApiHarness.ErrorCodeAsync(response));
        Assert.Null(api.AdminMerchants.LastList);
    }

    [Fact]
    public async Task An_admin_corrects_an_address_and_the_audit_row_is_staged()
    {
        await using var api = await SignedInAsync(KvittonRoles.Admin);

        var shop = api.AdminMerchantStore.Seed(
            Merchant.FirstSeen(MerchantName.From("ICA Maxi"), Now.AddYears(-1)));
        shop.RecordGeocodeSuccess(55.6m, 13.0m, Now.AddYears(-1));

        using var response = await api.PutAsync(
            $"/api/admin/merchants/{shop.Id.Value}",
            new { street = "Kungsgatan 9", postalCode = "903 21", city = "Umeå", countryCode = "SE" });

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal("Kungsgatan 9", shop.Address);
        Assert.Equal(MerchantGeocodeStatus.NotAttempted, shop.GeocodeStatus);
        Assert.Equal(1, api.UnitOfWork.Saves);

        var entry = Assert.Single(api.AuditLog.Entries);
        Assert.Equal("admin.merchant.address_corrected", entry.Action);
        Assert.Equal(shop.Id.ToString(), entry.TargetId);
        Assert.Equal(AdminEmail, entry.ActorEmail);
    }

    [Fact]
    public async Task Correcting_an_id_that_names_no_merchant_is_admin_merchant_not_found()
    {
        await using var api = await SignedInAsync(KvittonRoles.Admin);

        using var response = await api.PutAsync(
            $"/api/admin/merchants/{Guid.NewGuid()}",
            new { street = "Storgatan 1", city = "Malmö" });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("admin.merchant_not_found", await AuthApiHarness.ErrorCodeAsync(response));
        Assert.Empty(api.AuditLog.Entries);
    }

    [Fact]
    public async Task The_empty_guid_is_the_same_not_found_without_a_dispatch()
    {
        await using var api = await SignedInAsync(KvittonRoles.Admin);

        using var response = await api.PutAsync(
            $"/api/admin/merchants/{Guid.Empty}",
            new { city = "Malmö" });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Empty(api.AdminMerchantStore.Reads);
    }

    [Fact]
    public async Task A_correction_that_names_only_a_country_is_rejected()
    {
        await using var api = await SignedInAsync(KvittonRoles.Admin);

        var shop = api.AdminMerchantStore.Seed(
            Merchant.FirstSeen(MerchantName.From("ICA"), Now.AddYears(-1)));

        using var response = await api.PutAsync(
            $"/api/admin/merchants/{shop.Id.Value}",
            new { countryCode = "SE" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("validation.failed", await AuthApiHarness.ErrorCodeAsync(response));
        Assert.Empty(api.AuditLog.Entries);
    }

    [Fact]
    public async Task An_admin_merges_two_rows_and_the_counts_come_back()
    {
        await using var api = await SignedInAsync(KvittonRoles.Admin);

        api.AdminMerchantStore.MergeResult = new MerchantMergeCounts(ReceiptsRepointed: 6, RulesRepointed: 1);
        var survivor = api.AdminMerchantStore.Seed(
            Merchant.FirstSeen(MerchantName.From("Willys"), Now.AddYears(-1)));
        var duplicate = api.AdminMerchantStore.Seed(
            Merchant.FirstSeen(MerchantName.From("Willys AB"), Now.AddYears(-1)));

        using var response = await api.PostAsync(
            "/api/admin/merchants/merge",
            new { survivorId = survivor.Id.Value, duplicateId = duplicate.Id.Value });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var document = await AuthApiHarness.ReadJsonAsync(response);
        var body = document.RootElement;
        Assert.Equal(survivor.Id.Value, body.GetProperty("survivorId").GetGuid());
        Assert.Equal(6, body.GetProperty("receiptsRepointed").GetInt32());
        Assert.Equal(1, body.GetProperty("rulesRepointed").GetInt32());

        Assert.Single(api.AdminMerchantStore.Merges);

        var entry = Assert.Single(api.AuditLog.Entries);
        Assert.Equal("admin.merchant.merged", entry.Action);
        Assert.Equal(survivor.Id.ToString(), entry.TargetId);
    }

    [Fact]
    public async Task Merging_a_shop_into_itself_is_rejected()
    {
        await using var api = await SignedInAsync(KvittonRoles.Admin);

        var shop = api.AdminMerchantStore.Seed(
            Merchant.FirstSeen(MerchantName.From("Willys"), Now.AddYears(-1)));

        using var response = await api.PostAsync(
            "/api/admin/merchants/merge",
            new { survivorId = shop.Id.Value, duplicateId = shop.Id.Value });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("validation.failed", await AuthApiHarness.ErrorCodeAsync(response));
        Assert.Empty(api.AdminMerchantStore.Merges);
    }

    [Fact]
    public async Task A_merge_body_missing_an_id_is_rejected_without_a_dispatch()
    {
        await using var api = await SignedInAsync(KvittonRoles.Admin);

        using var response = await api.PostAsync(
            "/api/admin/merchants/merge",
            new { survivorId = Guid.NewGuid() });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("validation.failed", await AuthApiHarness.ErrorCodeAsync(response));
        Assert.Empty(api.AdminMerchantStore.Reads);
    }

    [Fact]
    public async Task Merging_when_a_row_is_missing_is_admin_merchant_not_found()
    {
        await using var api = await SignedInAsync(KvittonRoles.Admin);

        var survivor = api.AdminMerchantStore.Seed(
            Merchant.FirstSeen(MerchantName.From("Willys"), Now.AddYears(-1)));

        using var response = await api.PostAsync(
            "/api/admin/merchants/merge",
            new { survivorId = survivor.Id.Value, duplicateId = Guid.NewGuid() });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("admin.merchant_not_found", await AuthApiHarness.ErrorCodeAsync(response));
        Assert.Empty(api.AdminMerchantStore.Merges);
    }

    [Fact]
    public async Task An_ordinary_user_is_forbidden_from_every_route()
    {
        await using var api = await SignedInAsync(KvittonRoles.User);

        using var list = await api.GetAsync("/api/admin/merchants");
        using var correct = await api.PutAsync(
            $"/api/admin/merchants/{Guid.NewGuid()}", new { city = "Malmö" });
        using var merge = await api.PostAsync(
            "/api/admin/merchants/merge",
            new { survivorId = Guid.NewGuid(), duplicateId = Guid.NewGuid() });

        Assert.Equal(HttpStatusCode.Forbidden, list.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, correct.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, merge.StatusCode);
        Assert.Null(api.AdminMerchants.LastList);
        Assert.Empty(api.AdminMerchantStore.Reads);
        Assert.Empty(api.AuditLog.Entries);
    }

    [Fact]
    public async Task An_anonymous_caller_is_challenged()
    {
        await using var api = await AuthApiHarness.StartAsync();

        using var response = await api.GetAsync("/api/admin/merchants");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private static async Task<AuthApiHarness> SignedInAsync(string role)
    {
        var api = await AuthApiHarness.StartAsync();

        var email = role == KvittonRoles.Admin ? AdminEmail : UserEmail;

        api.Accounts.Add(email, Password, emailVerified: true, role);

        (await api.LoginAsync(email, Password)).Dispose();

        return api;
    }
}
