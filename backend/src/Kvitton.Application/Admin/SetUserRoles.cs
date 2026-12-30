using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;

namespace Kvitton.Application.Admin;

public sealed record SetUserRoles(
    Guid AdminUserId,
    string AdminEmail,
    string? IpAddress,
    Guid TargetUserId,
    IReadOnlyList<string> Roles) : IRequest<Result>;
