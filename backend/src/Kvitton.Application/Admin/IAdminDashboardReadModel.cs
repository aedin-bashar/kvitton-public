using Kvitton.Application.Receipts;
using Kvitton.Domain.Receipts;

namespace Kvitton.Application.Admin;

public interface IAdminDashboardReadModel
{
    public Task<AdminDashboardData> ReadAsync(
        AdminDashboardCriteria criteria,
        CancellationToken cancellationToken = default);
}

public sealed record AdminDashboardCriteria(
    string PeriodKey,
    DateTimeOffset NowUtc,
    DateTimeOffset ProcessingWindowStartUtc);

public sealed record AdminDashboardData(
    AdminUserCounts Users,
    IReadOnlyList<AdminReceiptStatusCount> ReceiptsByStatus,
    AdminQuotaGauge Quota,
    IReadOnlyList<AdminProcessingAttemptRecord> RecentAttempts,
    AdminDataQuality DataQuality);

public sealed record AdminUserCounts(int Total, int Verified, int LockedOut, int Admins);

public sealed record AdminReceiptStatusCount(ReceiptStatus Status, int Count);

public sealed record AdminQuotaGauge(
    int LimitPages,
    int CompletedPages,
    int ReservedPages,
    bool ProviderReportedExhausted,
    int UsersWithUsage,
    int UsersAtCap);

public sealed record AdminProcessingAttemptRecord(
    DateTimeOffset StartedAtUtc,
    ProcessingAttemptOutcome Outcome);

public sealed record AdminDataQuality(
    int ConfirmedReceipts,
    int InconsistentTotals,
    int CorrectedReceipts);
