using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Domain.Receipts;

namespace Kvitton.Application.Retention;

internal sealed class PurgeExpiredDataHandler
    : IRequestHandler<PurgeExpiredData, Result<PurgedExpiredData>>
{
    private readonly IExpiredDataCleaner _cleaner;
    private readonly IClock _clock;

    public PurgeExpiredDataHandler(IExpiredDataCleaner cleaner, IClock clock)
    {
        ArgumentNullException.ThrowIfNull(cleaner);
        ArgumentNullException.ThrowIfNull(clock);

        _cleaner = cleaner;
        _clock = clock;
    }

    public async Task<Result<PurgedExpiredData>> HandleAsync(
        PurgeExpiredData request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var now = _clock.UtcNow;
        var receiptsSoftDeletedBeforeUtc = now.AddDays(-Receipt.RetentionWindowDays);

        var purge = await _cleaner
            .PurgeAsync(now, receiptsSoftDeletedBeforeUtc, cancellationToken)
            .ConfigureAwait(false);

        return new PurgedExpiredData(purge.ReceiptsErased, purge.RefreshTokensErased);
    }
}
