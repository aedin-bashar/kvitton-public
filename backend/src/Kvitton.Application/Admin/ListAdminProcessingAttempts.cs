using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Receipts;

namespace Kvitton.Application.Admin;

public sealed record ListAdminProcessingAttempts(
    ProcessingAttemptOutcome? Outcome,
    Guid? ReceiptId,
    DateTimeOffset? FromUtc,
    DateTimeOffset? ToUtc,
    ReceiptListOrder Order,
    int Page,
    int PageSize)
    : IRequest<Result<AdminProcessingLogView>>
{
    public const int DefaultPageSize = 25;

    public const int MaxPageSize = 100;

    public int Skip => (int)Math.Min((long)(Page - 1) * PageSize, int.MaxValue);
}

public sealed record AdminProcessingLogView(
    IReadOnlyList<AdminProcessingAttemptRow> Attempts,
    int TotalCount,
    AdminProcessingLogSummary Summary);

public sealed record AdminProcessingLogSummary(
    int WindowAttempts,
    int Succeeded,
    int QuotaExhausted,
    int TechnicalFailures,
    decimal? SuccessRatePercent);
