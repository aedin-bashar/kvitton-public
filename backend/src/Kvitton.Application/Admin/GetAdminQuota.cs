using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;

namespace Kvitton.Application.Admin;

public sealed record GetAdminQuota : IRequest<Result<AdminQuotaView>>;

public sealed record AdminQuotaView(
    AdminDashboardQuota Global,
    IReadOnlyList<AdminQuotaUserRow> Users,
    IReadOnlyList<AdminQuotaWaitingRow> WaitingQueue);
