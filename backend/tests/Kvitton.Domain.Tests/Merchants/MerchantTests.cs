using Kvitton.Domain.Merchants;
using Kvitton.Domain.Receipts;

namespace Kvitton.Domain.Tests.Merchants;

public class MerchantTests
{
    private static readonly DateTimeOffset FirstSeenAt =
        new(2026, 7, 25, 11, 16, 0, TimeSpan.Zero);

    [Fact]
    public void A_receipt_can_supply_the_house_number_without_moving_the_shop_pin()
    {
        var shop = Merchant.FirstSeen(MerchantName.From("Testshop AB(123)"), FirstSeenAt);
        shop.DescribeAddress("Stora Exempels väg", "214 32", "MALMÖ", CountryCode.From("SE"));
        shop.RecordGeocodeSuccess(55.605056m, 13.003215m, FirstSeenAt);
        shop.DescribeAddress("Annan väg 40, 21432 Malmö", null, null, null);
        shop.DescribeAddress("Stora Exempelsväg 40, 21433 Malmö", null, null, null);
        Assert.Equal("Stora Exempels väg", shop.Address);
        shop.DescribeAddress("Stora Exempelsväg 40, 21432 Malmö", null, null, null);
        Assert.Equal("Stora Exempelsväg 40", shop.Address);
        Assert.Equal(MerchantGeocodeStatus.Success, shop.GeocodeStatus);
        Assert.Equal(55.605056m, shop.Latitude);
        Assert.Equal(13.003215m, shop.Longitude);
        Assert.Equal(FirstSeenAt, shop.GeocodedAtUtc);
    }

    [Fact]
    public void An_old_miss_with_only_a_shop_name_is_searched_once_more()
    {
        var shop = Merchant.FirstSeen(MerchantName.From("ICA Maxi Malmö Angsvagen"), FirstSeenAt);
        shop.DescribeAddress("ICA Maxi Malmö Angsvagen", null, null, null);
        Assert.True(shop.AddressOnlyRepeatsName());
        Assert.Equal(("ICA Maxi Malmö Angsvagen", null, null), shop.ShopSearch());
        shop.RecordGeocodeNotFound();
        Assert.True(shop.CanRetryShopSearch());
        shop.StructureAddressForGeocoding();
        Assert.Equal(MerchantGeocodeStatus.NotAttempted, shop.GeocodeStatus);
        shop.RecordGeocodeNotFound(FirstSeenAt);
        Assert.False(shop.CanRetryShopSearch());
    }

    [Theory]
    [InlineData("ICA", null, null)]
    [InlineData("Shop 123456789", "Malmö", null)]
    [InlineData("test@example.com", "Malmö", null)]
    [InlineData("ICA Maxi", "Oslo", "NO")]
    public void A_name_that_cannot_identify_a_swedish_shop_is_not_searched(string name, string? town, string? country)
    {
        var shop = Merchant.FirstSeen(MerchantName.From(name), FirstSeenAt);
        shop.DescribeAddress("Testgatan 1", null, town, country is null ? null : CountryCode.From(country));
        Assert.Null(shop.ShopSearch());
    }

    [Theory]
    [InlineData("Testshop AB(123)", "NO")]
    [InlineData("Testshop 123456789", "SE")]
    [InlineData("test@example.com", "SE")]
    public void Unsuitable_names_and_foreign_addresses_are_excluded_from_swedish_shop_search(string name, string country)
    {
        var shop = Merchant.FirstSeen(MerchantName.From(name), FirstSeenAt);
        shop.DescribeAddress("214 32 MALMÖ", null, null, CountryCode.From(country));
        Assert.Null(shop.PostalShop());
        shop.RecordGeocodeNotFound();
        Assert.False(shop.CanRetryPostalShop());
    }

    [Fact]
    public void A_new_reading_upgrades_only_the_same_postal_locality()
    {
        var shop = Merchant.FirstSeen(MerchantName.From("Testshop AB(123)"), FirstSeenAt);
        shop.DescribeAddress("214 32 MALMÖ", null, null, null);
        shop.RecordGeocodeNotFound();
        shop.DescribeAddress("Testgatan 1, 21433 Malmö", null, null, null);
        shop.DescribeAddress("Testgatan 1, 21432 Lund", null, null, null);
        Assert.True(shop.HasPostalOnlyAddress());
        shop.DescribeAddress("Stora Exempels väg 40, 21432 Malmö", null, null, null);
        Assert.Equal("Stora Exempels väg 40", shop.Address);
        Assert.Equal("21432", shop.PostalCode);
        Assert.Equal("Malmö", shop.City);
        Assert.Equal(MerchantGeocodeStatus.NotAttempted, shop.GeocodeStatus);
        Assert.False(shop.HasPostalOnlyAddress());
    }

    [Fact]
    public void A_second_miss_stays_settled_after_structuring_the_address()
    {
        var shop = Merchant.FirstSeen(MerchantName.From("Shop"), FirstSeenAt);
        shop.DescribeAddress("Testgatan 1, 123 45 Upplands Väsby", null, null, CountryCode.From("SE"));
        shop.RecordGeocodeNotFound();
        Assert.True(shop.CanStructureAddress());
        shop.StructureAddressForGeocoding();
        Assert.Equal("Upplands Väsby", shop.City);
        Assert.Equal("SE", shop.Country?.Value);
        Assert.Equal(MerchantGeocodeStatus.NotAttempted, shop.GeocodeStatus);
        shop.RecordGeocodeNotFound(FirstSeenAt);
        shop.StructureAddressForGeocoding();
        Assert.False(shop.CanStructureAddress());
        Assert.Equal(MerchantGeocodeStatus.NotFound, shop.GeocodeStatus);
    }

    [Theory]
    [InlineData("Kulthusgatan 1, 21586 Malmö", null, true)]
    [InlineData("Kulthusgatan 1, 21586 Malmö", "Other city", false)]
    [InlineData("Unknown 12345", null, false)]
    public void A_cached_match_or_ambiguous_address_is_untouched(string address, string? city, bool placed)
    {
        var shop = Merchant.FirstSeen(MerchantName.From("Shop"), FirstSeenAt);
        shop.DescribeAddress(address, null, city, null);
        if (placed)
        {
            shop.RecordGeocodeSuccess(55m, 13m, FirstSeenAt);
        }

        shop.StructureAddressForGeocoding();
        Assert.Equal(address, shop.Address);
        Assert.Equal(city, shop.City);
        Assert.Equal(placed ? 55m : (decimal?)null, shop.Latitude);
    }

    [Fact]
    public void A_new_merchant_carries_the_name_and_the_key_it_was_read_under()
    {
        var merchant = Merchant.FirstSeen(MerchantName.From("WILLY:S"), FirstSeenAt);

        Assert.Equal("WILLY:S", merchant.CanonicalName);
        Assert.Equal("willy s", merchant.NormalisedKey);
        Assert.Equal(FirstSeenAt, merchant.CreatedAtUtc);
    }

    [Fact]
    public void A_new_merchant_is_queued_for_geocoding_and_has_no_address()
    {
        var merchant = Merchant.FirstSeen(MerchantName.From("ICA Maxi"), FirstSeenAt);

        Assert.Equal(MerchantGeocodeStatus.NotAttempted, merchant.GeocodeStatus);
        Assert.Null(merchant.Address);
        Assert.Null(merchant.PostalCode);
        Assert.Null(merchant.City);
        Assert.Null(merchant.Country);
        Assert.False(merchant.HasWholeAddress);
    }

    [Fact]
    public void An_id_is_minted_per_merchant()
    {
        var one = Merchant.FirstSeen(MerchantName.From("ICA"), FirstSeenAt);
        var another = Merchant.FirstSeen(MerchantName.From("Coop"), FirstSeenAt);

        Assert.NotEqual(one.Id, another.Id);
        Assert.NotEqual(default, one.Id);
    }

    [Fact]
    public void The_instant_is_stored_in_utc()
    {
        var local = new DateTimeOffset(2026, 7, 25, 13, 16, 0, TimeSpan.FromHours(2));

        var merchant = Merchant.FirstSeen(MerchantName.From("ICA"), local);

        Assert.Equal(TimeSpan.Zero, merchant.CreatedAtUtc.Offset);
        Assert.Equal(local, merchant.CreatedAtUtc);
    }

    [Fact]
    public void A_name_is_required()
    {
        Assert.Throws<ArgumentNullException>(() => Merchant.FirstSeen(null!, FirstSeenAt));
    }

    [Fact]
    public void An_address_is_recorded_the_first_time_a_receipt_prints_one()
    {
        var merchant = Merchant.FirstSeen(MerchantName.From("WILLY:S"), FirstSeenAt);

        merchant.DescribeAddress(
            "Katrinelundsvägen 5",
            "212 45",
            "Malmö",
            CountryCode.From("SE"));

        Assert.Equal("Katrinelundsvägen 5", merchant.Address);
        Assert.Equal("212 45", merchant.PostalCode);
        Assert.Equal("Malmö", merchant.City);
        Assert.Equal("SE", merchant.Country!.Value);
        Assert.True(merchant.HasWholeAddress);
    }

    [Fact]
    public void A_second_receipt_does_not_move_the_shop()
    {
        var merchant = Merchant.FirstSeen(MerchantName.From("ICA Maxi"), FirstSeenAt);

        merchant.DescribeAddress("Storgatan 1", "111 22", "Malmö", CountryCode.From("SE"));
        merchant.DescribeAddress("Kungsgatan 9", "903 21", "Umeå", CountryCode.From("NO"));

        Assert.Equal("Storgatan 1", merchant.Address);
        Assert.Equal("111 22", merchant.PostalCode);
        Assert.Equal("Malmö", merchant.City);
        Assert.Equal("SE", merchant.Country!.Value);
    }

    [Fact]
    public void Only_the_parts_that_are_missing_are_filled_in()
    {
        var merchant = Merchant.FirstSeen(MerchantName.From("ICA Maxi"), FirstSeenAt);

        merchant.DescribeAddress(null, null, "Malmö", null);
        merchant.DescribeAddress("Storgatan 1", "111 22", "Umeå", CountryCode.From("SE"));

        Assert.Equal("Storgatan 1", merchant.Address);
        Assert.Equal("111 22", merchant.PostalCode);
        Assert.Equal("Malmö", merchant.City);
        Assert.Equal("SE", merchant.Country!.Value);
    }

    [Theory]
    [InlineData("  Storgatan 1  ", "Storgatan 1")]
    [InlineData("", null)]
    [InlineData("   ", null)]
    [InlineData(null, null)]
    public void A_blank_part_is_no_part_and_the_rest_is_trimmed(string? given, string? expected)
    {
        var merchant = Merchant.FirstSeen(MerchantName.From("ICA"), FirstSeenAt);

        merchant.DescribeAddress(given, null, null, null);

        Assert.Equal(expected, merchant.Address);
    }

    [Fact]
    public void A_part_too_long_for_its_column_is_dropped_rather_than_truncated()
    {
        var merchant = Merchant.FirstSeen(MerchantName.From("ICA"), FirstSeenAt);

        merchant.DescribeAddress(
            new string('a', Merchant.AddressMaxLength + 1),
            new string('1', Merchant.PostalCodeMaxLength + 1),
            new string('b', Merchant.CityMaxLength + 1),
            null);

        Assert.Null(merchant.Address);
        Assert.Null(merchant.PostalCode);
        Assert.Null(merchant.City);
    }

    [Fact]
    public void A_part_exactly_as_long_as_its_column_is_kept()
    {
        var merchant = Merchant.FirstSeen(MerchantName.From("ICA"), FirstSeenAt);
        var street = new string('a', Merchant.AddressMaxLength);

        merchant.DescribeAddress(street, null, null, null);

        Assert.Equal(street, merchant.Address);
    }

    [Fact]
    public void A_successful_geocode_records_the_coordinates_and_settles_the_status()
    {
        var merchant = Merchant.FirstSeen(MerchantName.From("ICA Maxi"), FirstSeenAt);

        merchant.RecordGeocodeSuccess(55.604040m, 13.001080m, FirstSeenAt.AddMinutes(5));

        Assert.Equal(MerchantGeocodeStatus.Success, merchant.GeocodeStatus);
        Assert.Equal(55.604040m, merchant.Latitude);
        Assert.Equal(13.001080m, merchant.Longitude);
        Assert.Equal(FirstSeenAt.AddMinutes(5), merchant.GeocodedAtUtc);
    }

    [Fact]
    public void The_geocoded_instant_is_stored_in_utc()
    {
        var merchant = Merchant.FirstSeen(MerchantName.From("ICA"), FirstSeenAt);
        var local = new DateTimeOffset(2026, 7, 25, 13, 21, 0, TimeSpan.FromHours(2));

        merchant.RecordGeocodeSuccess(55m, 13m, local);

        Assert.Equal(TimeSpan.Zero, merchant.GeocodedAtUtc!.Value.Offset);
        Assert.Equal(local, merchant.GeocodedAtUtc);
    }

    [Fact]
    public void A_second_success_never_moves_a_shop_that_has_already_been_found()
    {
        var merchant = Merchant.FirstSeen(MerchantName.From("ICA Maxi"), FirstSeenAt);

        merchant.RecordGeocodeSuccess(55.604040m, 13.001080m, FirstSeenAt.AddMinutes(5));
        merchant.RecordGeocodeSuccess(0m, 0m, FirstSeenAt.AddDays(1));

        Assert.Equal(55.604040m, merchant.Latitude);
        Assert.Equal(13.001080m, merchant.Longitude);
        Assert.Equal(FirstSeenAt.AddMinutes(5), merchant.GeocodedAtUtc);
    }

    [Fact]
    public void A_not_found_answer_is_recorded_with_no_coordinates()
    {
        var merchant = Merchant.FirstSeen(MerchantName.From("A shop that does not exist"), FirstSeenAt);

        merchant.RecordGeocodeNotFound();

        Assert.Equal(MerchantGeocodeStatus.NotFound, merchant.GeocodeStatus);
        Assert.Null(merchant.Latitude);
        Assert.Null(merchant.Longitude);
        Assert.Null(merchant.GeocodedAtUtc);
    }

    [Fact]
    public void A_not_found_answer_is_never_asked_again()
    {
        var merchant = Merchant.FirstSeen(MerchantName.From("A shop that does not exist"), FirstSeenAt);

        merchant.RecordGeocodeNotFound();
        merchant.RecordGeocodeSuccess(55m, 13m, FirstSeenAt.AddDays(1));

        Assert.Equal(MerchantGeocodeStatus.NotFound, merchant.GeocodeStatus);
        Assert.Null(merchant.Latitude);
    }

    [Fact]
    public void A_failed_attempt_is_recorded_and_carries_no_coordinates()
    {
        var merchant = Merchant.FirstSeen(MerchantName.From("ICA Maxi"), FirstSeenAt);

        merchant.RecordGeocodeFailure();

        Assert.Equal(MerchantGeocodeStatus.Failed, merchant.GeocodeStatus);
        Assert.Null(merchant.Latitude);
        Assert.Null(merchant.Longitude);
        Assert.Null(merchant.GeocodedAtUtc);
    }

    [Fact]
    public void A_failed_attempt_can_be_retried_and_can_still_succeed()
    {
        var merchant = Merchant.FirstSeen(MerchantName.From("ICA Maxi"), FirstSeenAt);

        merchant.RecordGeocodeFailure();
        merchant.RecordGeocodeFailure();
        merchant.RecordGeocodeSuccess(55.604040m, 13.001080m, FirstSeenAt.AddDays(1));

        Assert.Equal(MerchantGeocodeStatus.Success, merchant.GeocodeStatus);
        Assert.Equal(55.604040m, merchant.Latitude);
    }

    [Fact]
    public void A_failed_attempt_can_still_end_in_not_found()
    {
        var merchant = Merchant.FirstSeen(MerchantName.From("ICA Maxi"), FirstSeenAt);

        merchant.RecordGeocodeFailure();
        merchant.RecordGeocodeNotFound();

        Assert.Equal(MerchantGeocodeStatus.NotFound, merchant.GeocodeStatus);
    }

    [Fact]
    public void A_settled_merchant_ignores_a_later_failure()
    {
        var merchant = Merchant.FirstSeen(MerchantName.From("ICA Maxi"), FirstSeenAt);

        merchant.RecordGeocodeSuccess(55.604040m, 13.001080m, FirstSeenAt.AddMinutes(5));
        merchant.RecordGeocodeFailure();

        Assert.Equal(MerchantGeocodeStatus.Success, merchant.GeocodeStatus);
    }

    [Fact]
    public void An_address_can_still_be_filled_in_after_a_failed_geocode_attempt()
    {
        var merchant = Merchant.FirstSeen(MerchantName.From("ICA Maxi"), FirstSeenAt);
        merchant.DescribeAddress(null, null, "Malmö", null);

        merchant.RecordGeocodeFailure();
        merchant.DescribeAddress("Storgatan 1", "111 22", "Umeå", CountryCode.From("SE"));

        Assert.Equal("Storgatan 1", merchant.Address);
        Assert.Equal("111 22", merchant.PostalCode);
        Assert.Equal("Malmö", merchant.City);
        Assert.Equal("SE", merchant.Country!.Value);
    }

    [Fact]
    public void An_address_stops_updating_once_a_geocode_has_succeeded()
    {
        var merchant = Merchant.FirstSeen(MerchantName.From("ICA Maxi"), FirstSeenAt);
        merchant.DescribeAddress(null, null, "Malmö", null);

        merchant.RecordGeocodeSuccess(55.604040m, 13.001080m, FirstSeenAt.AddMinutes(5));
        merchant.DescribeAddress("Storgatan 1", "111 22", "Umeå", CountryCode.From("SE"));

        Assert.Null(merchant.Address);
        Assert.Null(merchant.PostalCode);
        Assert.Equal("Malmö", merchant.City);
    }

    [Fact]
    public void An_address_stops_updating_once_a_geocode_has_come_back_not_found()
    {
        var merchant = Merchant.FirstSeen(MerchantName.From("ICA Maxi"), FirstSeenAt);
        merchant.DescribeAddress(null, null, "Malmö", null);

        merchant.RecordGeocodeNotFound();
        merchant.DescribeAddress("Storgatan 1", "111 22", "Umeå", CountryCode.From("SE"));

        Assert.Null(merchant.Address);
        Assert.Equal("Malmö", merchant.City);
    }

    [Fact]
    public void A_correction_overwrites_every_part_and_re_queues_geocoding()
    {
        var merchant = Merchant.FirstSeen(MerchantName.From("ICA Maxi"), FirstSeenAt);
        merchant.DescribeAddress("Storgatan 1", "111 22", "Malmö", CountryCode.From("SE"));

        merchant.CorrectAddress("Kungsgatan 9", "903 21", "Umeå", CountryCode.From("SE"));

        Assert.Equal("Kungsgatan 9", merchant.Address);
        Assert.Equal("903 21", merchant.PostalCode);
        Assert.Equal("Umeå", merchant.City);
        Assert.Equal(MerchantGeocodeStatus.NotAttempted, merchant.GeocodeStatus);
    }

    [Fact]
    public void A_correction_clears_a_settled_geocode_and_its_coordinates()
    {
        var merchant = Merchant.FirstSeen(MerchantName.From("ICA Maxi"), FirstSeenAt);
        merchant.DescribeAddress("Storgatan 1", "111 22", "Malmö", CountryCode.From("SE"));
        merchant.RecordGeocodeSuccess(55.6m, 13.0m, FirstSeenAt.AddMinutes(5));

        merchant.CorrectAddress("Kungsgatan 9", null, "Umeå", null);

        Assert.Equal("Kungsgatan 9", merchant.Address);
        Assert.Null(merchant.PostalCode);
        Assert.Null(merchant.Country);
        Assert.Null(merchant.Latitude);
        Assert.Null(merchant.Longitude);
        Assert.Null(merchant.GeocodedAtUtc);
        Assert.Equal(MerchantGeocodeStatus.NotAttempted, merchant.GeocodeStatus);
    }

    [Fact]
    public void A_correction_that_sets_no_street_postal_code_or_city_is_refused()
    {
        var merchant = Merchant.FirstSeen(MerchantName.From("ICA Maxi"), FirstSeenAt);

        Assert.Throws<ArgumentException>(() =>
            merchant.CorrectAddress(null, null, null, CountryCode.From("SE")));
    }

    [Fact]
    public void A_corrected_part_too_long_for_its_column_is_refused_not_dropped()
    {
        var merchant = Merchant.FirstSeen(MerchantName.From("ICA Maxi"), FirstSeenAt);

        Assert.Throws<ArgumentException>(() =>
            merchant.CorrectAddress(new string('a', Merchant.AddressMaxLength + 1), null, "Umeå", null));
    }
}
