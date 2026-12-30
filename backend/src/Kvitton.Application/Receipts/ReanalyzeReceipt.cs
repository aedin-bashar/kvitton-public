using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Merchants;
using Kvitton.Domain.Receipts;

namespace Kvitton.Application.Receipts;

public sealed record ReanalyzeReceipt(Guid UserId, ReceiptId Id, bool Automatic = false) : IRequest<Result>;

internal sealed class ReanalyzeReceiptHandler(
    IReceiptRepository receipts, IMerchantRepository merchants, IUnitOfWork unitOfWork, IClock clock, ReceiptReanalysisAvailability availability)
    : IRequestHandler<ReanalyzeReceipt, Result>
{
    public async Task<Result> HandleAsync(ReanalyzeReceipt request, CancellationToken cancellationToken)
    {
        var receipt = await receipts.FindAsync(request.Id, request.UserId, cancellationToken)
            .ConfigureAwait(false);
        if (receipt is null)
        {
            return ReceiptErrors.NotFound;
        }

        var checkAddress = request.Automatic && !receipt.HasSloganMerchant && !receipt.HasPaymentItem
            && (receipt.AnalysisIssues & ReceiptReanalysis.MissingCoreFields) == 0;
        var shop = checkAddress && receipt.MerchantId is { } id
            ? (await merchants.ListByIdsAsync([id], cancellationToken).ConfigureAwait(false)).SingleOrDefault()
            : null;
        if (!availability.Enabled || (checkAddress && shop?.HasPostalOnlyAddress() != true)
            || (await receipts.WithStoredImagesAsync(request.UserId, [receipt.Id], cancellationToken)
                .ConfigureAwait(false)).Count == 0
            || !receipt.RequestReanalysis(clock.UtcNow, manual: !request.Automatic, addressCandidate: shop))
        {
            return ReceiptErrors.InvalidState;
        }
        return await unitOfWork.TrySaveChangesAsync(cancellationToken).ConfigureAwait(false)
            ? Result.Success() : ReceiptErrors.InvalidState;
    }
}
