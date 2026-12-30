using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;

namespace Kvitton.Application.Admin;

public sealed record SendAdminTestEmail(
    Guid AdminUserId,
    string AdminEmail,
    string? IpAddress) : IRequest<Result<AdminTestEmailOutcome>>;

public sealed record AdminTestEmailOutcome(bool Sent, string? FailureReason);
