using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;

namespace Kvitton.Application.Admin;

public sealed record UnlockUser(
    Guid AdminUserId,
    string AdminEmail,
    string? IpAddress,
    Guid TargetUserId) : IRequest<Result>;
