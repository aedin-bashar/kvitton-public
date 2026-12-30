namespace Kvitton.Application.Geocoding;

public interface IGeocoder
{
    public Task<GeocodeResult> GeocodeAsync(
        GeocodeQuery query,
        CancellationToken cancellationToken = default);
}
