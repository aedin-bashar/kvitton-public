using Kvitton.Application.Geocoding;

namespace Kvitton.Application.Tests.Geocoding;

public class GeocodeResultTests
{
    [Fact]
    public void Success_carries_the_coordinates()
    {
        var result = GeocodeResult.Success(59.334591m, 18.063240m);

        Assert.Equal(GeocodeOutcome.Success, result.Outcome);
        Assert.True(result.IsSuccess);
        Assert.Equal(59.334591m, result.Latitude);
        Assert.Equal(18.063240m, result.Longitude);
        Assert.Null(result.ErrorDetail);
    }

    [Fact]
    public void Not_found_carries_no_coordinates_and_is_not_a_success()
    {
        var result = GeocodeResult.NotFound();

        Assert.Equal(GeocodeOutcome.NotFound, result.Outcome);
        Assert.False(result.IsSuccess);
        Assert.Null(result.Latitude);
        Assert.Null(result.Longitude);
    }

    [Fact]
    public void Failed_carries_the_detail_and_no_coordinates()
    {
        var result = GeocodeResult.Failed("Could not reach Nominatim.");

        Assert.Equal(GeocodeOutcome.Failed, result.Outcome);
        Assert.False(result.IsSuccess);
        Assert.Null(result.Latitude);
        Assert.Equal("Could not reach Nominatim.", result.ErrorDetail);
    }

    [Fact]
    public void Failed_needs_no_detail()
    {
        Assert.Null(GeocodeResult.Failed().ErrorDetail);
    }
}
