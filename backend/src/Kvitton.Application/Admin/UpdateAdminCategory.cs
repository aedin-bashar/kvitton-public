using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Domain.Categories;

namespace Kvitton.Application.Admin;

public sealed record UpdateAdminCategory(
    Guid AdminUserId,
    string AdminEmail,
    string? IpAddress,
    CategoryId CategoryId,
    string NameSv,
    string NameEn,
    string IconName,
    string ColorHex,
    bool IsActive) : IRequest<Result<AdminCategorySummary>>;
