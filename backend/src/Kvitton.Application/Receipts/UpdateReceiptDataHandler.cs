using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Merchants;
using Kvitton.Domain.Receipts;

namespace Kvitton.Application.Receipts;

internal sealed class UpdateReceiptDataHandler : IRequestHandler<UpdateReceiptData, Result>
{
    private readonly IReceiptRepository _receipts;
    private readonly IMerchantDirectory _merchants;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IClock _clock;

    public UpdateReceiptDataHandler(
        IReceiptRepository receipts,
        IMerchantDirectory merchants,
        IUnitOfWork unitOfWork,
        IClock clock)
    {
        ArgumentNullException.ThrowIfNull(receipts);
        ArgumentNullException.ThrowIfNull(merchants);
        ArgumentNullException.ThrowIfNull(unitOfWork);
        ArgumentNullException.ThrowIfNull(clock);

        _receipts = receipts;
        _merchants = merchants;
        _unitOfWork = unitOfWork;
        _clock = clock;
    }

    public async Task<Result> HandleAsync(
        UpdateReceiptData request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var receipt = await _receipts
            .FindAsync(request.Id, request.UserId, cancellationToken)
            .ConfigureAwait(false);

        if (receipt is null)
        {
            return ReceiptErrors.NotFound;
        }

        if (receipt.Status is not (ReceiptStatus.NeedsReview or ReceiptStatus.Confirmed))
        {
            return ReceiptErrors.InvalidState;
        }

        if (!NamesOnlyItemsItHas(receipt, request.Corrections))
        {
            return ReceiptErrors.InvalidState;
        }

        var now = _clock.UtcNow;

        receipt.UpdateExtractedData(request.Corrections, now);

        if (receipt.MerchantId is null && receipt.Merchant is { } merchantName)
        {
            var merchant = await _merchants
                .ResolveAsync(merchantName.Value, address: null, now, cancellationToken)
                .ConfigureAwait(false);

            receipt.FileUnder(merchant, now);
        }

        await _unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return Result.Success();
    }

    private static bool NamesOnlyItemsItHas(Receipt receipt, ReceiptCorrections corrections)
    {
        var named = new HashSet<Guid>();

        foreach (var correction in corrections.Items)
        {
            if (correction?.Id is not { } id)
            {
                continue;
            }

            if (!named.Add(id))
            {
                return false;
            }

            if (receipt.Items.All(item => item.Id != id))
            {
                return false;
            }
        }

        return true;
    }
}
