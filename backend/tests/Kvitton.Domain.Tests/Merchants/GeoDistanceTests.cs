using Kvitton.Domain.Merchants;

namespace Kvitton.Domain.Tests.Merchants;

public class GeoDistanceTests
{
    [Fact]
    public void One_degree_of_latitude_is_about_a_hundred_and_eleven_kilometres()
    {
        var km = GeoDistance.Kilometres(0m, 0m, 1m, 0m);

        Assert.InRange(km, 111.0, 111.4);
    }

    [Fact]
    public void A_degree_of_longitude_is_shorter_the_further_north_it_is()
    {
        var atEquator = GeoDistance.Kilometres(0m, 0m, 0m, 1m);
        var atSixtyNorth = GeoDistance.Kilometres(60m, 0m, 60m, 1m);

        Assert.InRange(atEquator, 111.0, 111.7);
        Assert.InRange(atSixtyNorth, 55.4, 56.2);
    }

    [Fact]
    public void The_two_biggest_Swedish_cities_are_the_distance_everyone_quotes_apart()
    {
        var km = GeoDistance.Kilometres(59.3293m, 18.0686m, 57.7089m, 11.9746m);

        Assert.InRange(km, 390.0, 410.0);
    }

    [Fact]
    public void A_point_is_no_distance_from_itself()
    {
        Assert.Equal(0.0, GeoDistance.Kilometres(59.3293m, 18.0686m, 59.3293m, 18.0686m), precision: 6);
    }

    [Fact]
    public void The_distance_reads_the_same_both_ways()
    {
        var there = GeoDistance.Kilometres(59.3293m, 18.0686m, 55.6050m, 13.0038m);
        var back = GeoDistance.Kilometres(55.6050m, 13.0038m, 59.3293m, 18.0686m);

        Assert.Equal(there, back, precision: 9);
    }

    [Theory]
    [InlineData(59.0, 18.0, 55.0, 13.0)]
    [InlineData(-33.9, 151.2, 40.7, -74.0)]
    [InlineData(0.0, 179.0, 0.0, -179.0)]
    public void The_distance_is_never_negative(double lat1, double lon1, double lat2, double lon2)
    {
        var km = GeoDistance.Kilometres((decimal)lat1, (decimal)lon1, (decimal)lat2, (decimal)lon2);

        Assert.True(km >= 0.0);
    }

    [Fact]
    public void The_antimeridian_is_not_a_wall()
    {
        var km = GeoDistance.Kilometres(0m, 179.5m, 0m, -179.5m);

        Assert.InRange(km, 100.0, 120.0);
    }
}
