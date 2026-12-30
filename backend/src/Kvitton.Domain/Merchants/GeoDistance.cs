namespace Kvitton.Domain.Merchants;

public static class GeoDistance
{
    public const double EarthRadiusKilometres = 6371.0088;

    public static double Kilometres(
        decimal latitude1,
        decimal longitude1,
        decimal latitude2,
        decimal longitude2)
    {
        var lat1 = DegreesToRadians((double)latitude1);
        var lat2 = DegreesToRadians((double)latitude2);
        var deltaLat = DegreesToRadians((double)(latitude2 - latitude1));
        var deltaLon = DegreesToRadians((double)(longitude2 - longitude1));

        var h = (Math.Sin(deltaLat / 2) * Math.Sin(deltaLat / 2))
            + (Math.Cos(lat1) * Math.Cos(lat2) * Math.Sin(deltaLon / 2) * Math.Sin(deltaLon / 2));

        return 2 * EarthRadiusKilometres * Math.Asin(Math.Min(1.0, Math.Sqrt(h)));
    }

    private static double DegreesToRadians(double degrees) => degrees * (Math.PI / 180.0);
}
