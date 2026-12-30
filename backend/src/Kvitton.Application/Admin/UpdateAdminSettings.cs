using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;

namespace Kvitton.Application.Admin;

public sealed record UpdateAdminSettings(
    Guid AdminUserId,
    string AdminEmail,
    string? IpAddress,
    bool? SignupOpen,
    int? DefaultUserMonthlyPages,
    string? MaintenanceBannerText) : IRequest<Result<AdminSettings>>;
