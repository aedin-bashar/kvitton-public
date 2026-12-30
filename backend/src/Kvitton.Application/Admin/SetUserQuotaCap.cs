using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Domain.Quotas;

namespace Kvitton.Application.Admin;

public sealed record SetUserQuotaCap(
    Guid AdminUserId,
    string AdminEmail,
    string? IpAddress,
    Guid TargetUserId,
    int? CapPages) : IRequest<Result<AdminUserQuota>>;
