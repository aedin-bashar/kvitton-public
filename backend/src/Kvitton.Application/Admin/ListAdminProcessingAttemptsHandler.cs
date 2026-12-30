using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Receipts;

namespace Kvitton.Application.Admin;

internal sealed class ListAdminProcessingAttemptsHandler
    : IRequestHandler<ListAdminProcessingAttempts, Result<AdminProcessingLogView>>
{
    private readonly IAdminProcessingAttemptReadModel _attempts;

    public ListAdminProcessingAttemptsHandler(IAdminProcessingAttemptReadModel attempts)
    {
        ArgumentNullException.ThrowIfNull(attempts);

        _attempts = attempts;
    }

    public async Task<Result<AdminProcessingLogView>> HandleAsync(
        ListAdminProcessingAttempts request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var page = await _attempts
            .ListAsync(
                new AdminProcessingAttemptCriteria(
                    request.Outcome,
                    request.ReceiptId,
                    request.FromUtc,
                    request.ToUtc,
                    request.Order,
                    request.Skip,
                    request.PageSize),
                cancellationToken)
            .ConfigureAwait(false);

        return new AdminProcessingLogView(page.Rows, page.TotalCount, Summarise(page.WindowOutcomeCounts));
    }

    private static AdminProcessingLogSummary Summarise(
        IReadOnlyList<AdminProcessingAttemptOutcomeCount> counts)
    {
        var total = counts.Sum(entry => entry.Count);
        var succeeded = Count(counts, ProcessingAttemptOutcome.Succeeded);
        var quotaExhausted = Count(counts, ProcessingAttemptOutcome.QuotaExhausted);
        var technicalFailures = counts
            .Where(entry => IsTechnicalFailure(entry.Outcome))
            .Sum(entry => entry.Count);

        var terminal = succeeded + technicalFailures;

        var rate = terminal is 0
            ? (decimal?)null
            : Math.Round(succeeded / (decimal)terminal * 100m, 1);

        return new AdminProcessingLogSummary(total, succeeded, quotaExhausted, technicalFailures, rate);
    }

    private static int Count(
        IReadOnlyList<AdminProcessingAttemptOutcomeCount> counts,
        ProcessingAttemptOutcome outcome) =>
        counts.Where(entry => entry.Outcome == outcome).Sum(entry => entry.Count);

    private static bool IsTechnicalFailure(ProcessingAttemptOutcome outcome) => outcome is
        ProcessingAttemptOutcome.Throttled
        or ProcessingAttemptOutcome.Unreadable
        or ProcessingAttemptOutcome.ProviderError
        or ProcessingAttemptOutcome.InternalError;
}
