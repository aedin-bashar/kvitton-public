using System.ComponentModel.DataAnnotations;

namespace Kvitton.Infrastructure.Geocoding;

public enum GeocodingProvider
{
    Nominatim = 0,
}

public sealed class GeocodingOptions
{
    public const string SectionName = "Geocoding";

    public const double MaximumRequestsPerSecond = 1.0;

    [EnumDataType(typeof(GeocodingProvider))]
    public GeocodingProvider Provider { get; set; } = GeocodingProvider.Nominatim;

    [Required]
    public string UserAgent { get; set; } = "Kvitton/1.0 (+https://github.com/aedin-bashar/kvitton-public)";

    [Range(0.01, MaximumRequestsPerSecond)]
    public double RequestsPerSecond { get; set; } = MaximumRequestsPerSecond;

    public bool Enabled { get; set; } = true;
}
