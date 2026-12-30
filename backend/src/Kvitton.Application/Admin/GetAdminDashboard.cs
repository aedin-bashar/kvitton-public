using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Domain.Receipts;

namespace Kvitton.Application.Admin;

public sealed record GetAdminDashboard : IRequest<Result<AdminDashboardView>>;

public sealed record AdminDashboardView(
    DateTimeOffset GeneratedAtUtc,
    DateTimeOffset StartedAtUtc,
    TimeSpan Uptime,
    AdminDashboardUsers Users,
    AdminDashboardReceipts Receipts,
    AdminDashboardQuota Quota,
    AdminDashboardProcessing Processing,
    AdminDashboardDataQuality DataQuality,
    IReadOnlyList<AdminDashboardWorker> Workers,
    IReadOnlyList<AdminDashboardDay> DailyProcessing);

public sealed record AdminDashboardUsers(
    int Total,
    int Verified,
    int Unverified,
    int LockedOut,
    int Admins);

public sealed record AdminDashboardReceipts(
    int Total,
    IReadOnlyList<AdminReceiptStatusTally> ByStatus);

public sealed record AdminReceiptStatusTally(string Status, int Count);

public sealed record AdminDashboardQuota(
    string PeriodKey,
    int LimitPages,
    int CompletedPages,
    int ReservedPages,
    int RemainingPages,
    bool ProviderReportedExhausted,
    int UsersWithUsage,
    int UsersAtCap);

public sealed record AdminDashboardProcessing(
    int WindowDays,
    int Attempts,
    int Succeeded,
    int Failed,
    decimal? FailureRatePercent);

public sealed record AdminDashboardDataQuality(
    int ConfirmedReceipts,
    int InconsistentTotals,
    int CorrectedReceipts);

public sealed record AdminDashboardWorker(
    string Name,
    DateTimeOffset? LastRunAtUtc,
    bool? LastRunSucceeded,
    long? SecondsSinceLastRun);

public sealed record AdminDashboardDay(DateOnly Date, int Processed, int Failed);
