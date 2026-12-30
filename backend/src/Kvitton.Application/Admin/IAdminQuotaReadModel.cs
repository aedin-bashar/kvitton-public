using Kvitton.Domain.Receipts;

namespace Kvitton.Application.Admin;

public interface IAdminQuotaReadModel
{
    public Task<AdminQuotaData> ReadAsync(
        AdminQuotaReadCriteria criteria,
        CancellationToken cancellationToken = default);
}

public sealed record AdminQuotaReadCriteria(string PeriodKey, DateTimeOffset NowUtc);

public sealed record AdminQuotaData(
    AdminQuotaGauge Global,
    IReadOnlyList<AdminQuotaUserRow> Users,
    IReadOnlyList<AdminQuotaWaitingRow> WaitingQueue);

public sealed record AdminQuotaUserRow(
    Guid UserId,
    string Email,
    IReadOnlyList<string> Roles,
    int PagesUsed,
    int PagesReserved,
    int? CapOverride,
    int BonusPages,
    int EffectiveCap,
    int WaitingCount);

public sealed record AdminQuotaWaitingRow(
    ReceiptId ReceiptId,
    Guid UserId,
    string Email,
    DateTimeOffset WaitingSinceUtc,
    ReceiptWaitingReason WaitingReason,
    DateTimeOffset? NextAutomaticRetryAtUtc);
