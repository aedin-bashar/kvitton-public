namespace Kvitton.Application.Profile;

public sealed record ProfileView(
    string? DisplayName,
    bool EmailVerified,
    string LanguageCode,
    string CurrencyCode,
    string? HomeCity);
