using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;

namespace Kvitton.Application.Receipts;

internal sealed class ClearReceiptLocationsHandler
    : IRequestHandler<ClearReceiptLocations, Result<ClearedReceiptLocations>>
{
    private readonly IReceiptRepository _receipts;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IClock _clock;

    public ClearReceiptLocationsHandler(
        IReceiptRepository receipts,
        IUnitOfWork unitOfWork,
        IClock clock)
    {
        ArgumentNullException.ThrowIfNull(receipts);
        ArgumentNullException.ThrowIfNull(unitOfWork);
        ArgumentNullException.ThrowIfNull(clock);

        _receipts = receipts;
        _unitOfWork = unitOfWork;
        _clock = clock;
    }

    public async Task<Result<ClearedReceiptLocations>> HandleAsync(
        ClearReceiptLocations request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var receipts = await _receipts
            .FindWithLocationAsync(request.UserId, cancellationToken)
            .ConfigureAwait(false);

        var now = _clock.UtcNow;
        var cleared = 0;

        foreach (var receipt in receipts)
        {
            if (receipt.ClearLocation(now))
            {
                cleared++;
            }
        }

        await _unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return new ClearedReceiptLocations(cleared);
    }
}
