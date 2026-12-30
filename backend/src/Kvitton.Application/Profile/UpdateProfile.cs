using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;

namespace Kvitton.Application.Profile;

public sealed record UpdateProfile(
    Guid UserId,
    string? DisplayName,
    string LanguageCode,
    string CurrencyCode,
    string? HomeCity) : IRequest<Result<ProfileView>>;
