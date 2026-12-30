using Kvitton.Application.Geocoding;
using Kvitton.Domain.Merchants;

namespace Kvitton.Application.Tests.Geocoding;

public class GeocodeQueryTests
{
    [Fact]
    public void A_full_address_keeps_every_part()
    {
        var query = GeocodeQuery.Create("Kungsgatan 1", "111 43", "Stockholm", CountryCode.From("SE"));

        Assert.Equal("Kungsgatan 1", query.Street);
        Assert.Equal("111 43", query.PostalCode);
        Assert.Equal("Stockholm", query.City);
        Assert.Equal("SE", query.Country?.Value);
    }

    [Fact]
    public void A_city_alone_is_enough()
    {
        var query = GeocodeQuery.Create(street: null, postalCode: null, "Stockholm", country: null);

        Assert.Null(query.Street);
        Assert.Null(query.PostalCode);
        Assert.Equal("Stockholm", query.City);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Blank_parts_are_trimmed_to_null(string? blank)
    {
        var query = GeocodeQuery.Create(blank, blank, "Stockholm", country: null);

        Assert.Null(query.Street);
        Assert.Null(query.PostalCode);
    }

    [Fact]
    public void Leading_and_trailing_whitespace_is_trimmed()
    {
        var query = GeocodeQuery.Create("  Kungsgatan 1  ", null, null, country: null);

        Assert.Equal("Kungsgatan 1", query.Street);
    }

    [Fact]
    public void A_country_alone_is_not_enough()
    {
        var failure = Assert.Throws<ArgumentException>(
            () => GeocodeQuery.Create(street: null, postalCode: null, city: null, CountryCode.From("SE")));

        Assert.Contains("street, a postal code or a city", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Every_part_blank_is_refused()
    {
        Assert.Throws<ArgumentException>(
            () => GeocodeQuery.Create(street: null, postalCode: null, city: null, country: null));
    }
}
