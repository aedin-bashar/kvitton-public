using System.Net;
using System.Text.Json;
using Kvitton.Api.Tests.AuthFlow;
using Kvitton.Application.Geocoding;
using Kvitton.Application.Identity;
using Kvitton.Application.Profile;

namespace Kvitton.Api.Tests.Endpoints;

public class ProfileEndpointTests
{
    private const string Email = "profil@example.com";
    private const string Password = "Str0ngPassword";

    [Fact]
    public async Task A_missing_profile_can_be_opened_and_saved()
    {
        await using var api = await SignedInAsync(emailVerified: true);
        Assert.Null(api.Profiles.Row);

        using var response = await api.GetAsync("/api/me/profile");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(Stored(api), api.Profiles.Row);

        using var saved = await api.PutAsync("/api/me/profile", Whole("Uppsala"));
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        Assert.Equal("Uppsala", api.Profiles.Row!.HomeCity);
    }

    [Fact]
    public async Task Get_answers_the_stored_fields_and_the_verified_flag()
    {
        await using var api = await SignedInAsync(emailVerified: true);

        api.Profiles.Seed(Stored(api) with
        {
            DisplayName = "Bo Andersson",
            LanguageCode = "en",
            HomeCity = "Göteborg",
        });

        using var response = await api.GetAsync("/api/me/profile");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var document = await AuthApiHarness.ReadJsonAsync(response);
        var body = document.RootElement;

        Assert.Equal("Bo Andersson", body.GetProperty("displayName").GetString());
        Assert.True(body.GetProperty("emailVerified").GetBoolean());
        Assert.Equal("en", body.GetProperty("languageCode").GetString());
        Assert.Equal("SEK", body.GetProperty("currencyCode").GetString());
        Assert.Equal("Göteborg", body.GetProperty("homeCity").GetString());
    }

    [Fact]
    public async Task The_body_has_exactly_the_five_fields_the_client_reads_and_not_the_address()
    {
        await using var api = await SignedInAsync(emailVerified: false);
        api.Profiles.Seed(Stored(api));

        using var response = await api.GetAsync("/api/me/profile");
        using var document = await AuthApiHarness.ReadJsonAsync(response);

        List<string> expected = ["displayName", "emailVerified", "languageCode", "currencyCode", "homeCity"];

        Assert.Equal(
            expected,
            document.RootElement.EnumerateObject().Select(property => property.Name).ToList());

        Assert.Equal(JsonValueKind.Null, document.RootElement.GetProperty("displayName").ValueKind);
        Assert.DoesNotContain(Email, document.RootElement.GetRawText(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task An_anonymous_caller_is_refused()
    {
        await using var api = await AuthApiHarness.StartAsync();

        using var get = await api.GetAsync("/api/me/profile");
        using var put = await api.PutAsync("/api/me/profile", Whole("Stockholm"));

        Assert.Equal(HttpStatusCode.Unauthorized, get.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, put.StatusCode);
    }

    [Fact]
    public async Task Put_saves_a_changed_home_city_geocodes_it_and_answers_the_new_state()
    {
        await using var api = await SignedInAsync(emailVerified: true);
        api.Profiles.Seed(Stored(api) with { HomeCity = "Stockholm" });
        api.Geocoder.Result = GeocodeResult.Success(57.7089m, 11.9746m);

        using var response = await api.PutAsync("/api/me/profile", Whole("Göteborg"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var document = await AuthApiHarness.ReadJsonAsync(response);
        Assert.Equal("Göteborg", document.RootElement.GetProperty("homeCity").GetString());

        Assert.Equal("Göteborg", Assert.Single(api.Geocoder.Requests).City);
        Assert.Equal(1, api.Profiles.Writes);
        Assert.Equal("Göteborg", api.Profiles.Row!.HomeCity);
        Assert.Equal(57.7089m, api.Profiles.Row!.HomeLatitude);
        Assert.Equal("SE", api.Profiles.Row!.HomeCountryCode);
    }

    [Fact]
    public async Task Put_clearing_the_home_city_nulls_it_and_its_coordinates()
    {
        await using var api = await SignedInAsync(emailVerified: true);
        api.Profiles.Seed(Stored(api) with
        {
            HomeCity = "Stockholm",
            HomeCountryCode = "SE",
            HomeLatitude = 59.329m,
            HomeLongitude = 18.068m,
            HomeGeocodedAtUtc = DateTimeOffset.UtcNow.AddDays(-3),
        });

        using var response = await api.PutAsync("/api/me/profile", Whole(homeCity: null));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var document = await AuthApiHarness.ReadJsonAsync(response);
        Assert.Equal(JsonValueKind.Null, document.RootElement.GetProperty("homeCity").ValueKind);

        Assert.Empty(api.Geocoder.Requests);
        Assert.Null(api.Profiles.Row!.HomeCity);
        Assert.Null(api.Profiles.Row!.HomeLatitude);
        Assert.Null(api.Profiles.Row!.HomeGeocodedAtUtc);
    }

    [Fact]
    public async Task Put_with_an_unsupported_language_is_400_validation_failed()
    {
        await using var api = await SignedInAsync(emailVerified: true);
        api.Profiles.Seed(Stored(api));

        using var response = await api.PutAsync(
            "/api/me/profile",
            new { displayName = (string?)null, languageCode = "de", currencyCode = "SEK", homeCity = (string?)null });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("validation.failed", await AuthApiHarness.ErrorCodeAsync(response));
        Assert.Equal(0, api.Profiles.Writes);
    }

    [Fact]
    public async Task The_two_reads_are_made_for_the_signed_in_account()
    {
        await using var api = await SignedInAsync(emailVerified: true);

        var userId = api.Accounts.Find(Email)!.Id;
        api.Profiles.Seed(Stored(api));
        api.Geocoder.Result = GeocodeResult.Success(59.329m, 18.068m);

        using var response = await api.PutAsync("/api/me/profile", Whole("Uppsala"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        Assert.Equal(userId, api.Profiles.Row!.UserId);
    }

    [Fact]
    public async Task The_profile_is_not_cached()
    {
        await using var api = await SignedInAsync(emailVerified: true);
        api.Profiles.Seed(Stored(api));

        using var response = await api.GetAsync("/api/me/profile");

        Assert.Null(response.Headers.CacheControl);
    }

    private static object Whole(string? homeCity) =>
        new { displayName = (string?)null, languageCode = "sv", currencyCode = "SEK", homeCity };

    private static StoredUserProfile Stored(AuthApiHarness api) => new(
        api.Accounts.Find(Email)!.Id,
        DisplayName: string.Empty,
        LanguageCode: "sv",
        CurrencyCode: "SEK",
        HomeCity: null,
        HomeCountryCode: null,
        HomeLatitude: null,
        HomeLongitude: null,
        HomeGeocodedAtUtc: null);

    private static async Task<AuthApiHarness> SignedInAsync(bool emailVerified)
    {
        var api = await AuthApiHarness.StartAsync();

        api.Accounts.Add(Email, Password, emailVerified, KvittonRoles.User);

        (await api.LoginAsync(Email, Password)).Dispose();

        return api;
    }
}
