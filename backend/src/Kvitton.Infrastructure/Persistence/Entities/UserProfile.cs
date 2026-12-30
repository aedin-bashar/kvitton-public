namespace Kvitton.Infrastructure.Persistence.Entities;

public class UserProfile
{
    public Guid Id { get; set; }

    public Guid UserId { get; set; }

    public string DisplayName { get; set; } = string.Empty;

    public string LanguageCode { get; set; } = "sv";

    public string CurrencyCode { get; set; } = "SEK";

    public string? HomeCity { get; set; }

    public string? HomeCountryCode { get; set; }

    public decimal? HomeLatitude { get; set; }

    public decimal? HomeLongitude { get; set; }

    public DateTimeOffset? HomeGeocodedAtUtc { get; set; }

    public DateTimeOffset CreatedAtUtc { get; set; }

    public DateTimeOffset UpdatedAtUtc { get; set; }
}
