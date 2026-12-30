using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Domain.Quotas;

namespace Kvitton.Application.Admin;

public sealed record GrantUserBonusPages(
    Guid AdminUserId,
    string AdminEmail,
    string? IpAddress,
    Guid TargetUserId,
    int Pages) : IRequest<Result<AdminUserQuota>>;
