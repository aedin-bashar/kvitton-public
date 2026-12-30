using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Common.Validation;
using Kvitton.Application.Receipts;
using Kvitton.Domain.Receipts;
using Kvitton.Domain.Warranties;

namespace Kvitton.Application.Warranties;

internal sealed class CreateWarrantyHandler : IRequestHandler<CreateWarranty, Result<WarrantyView>>
{
    private readonly IWarrantyRepository _warranties;
    private readonly IReceiptRepository _receipts;
    private readonly IClock _clock;
    private readonly IUnitOfWork _unitOfWork;

    public CreateWarrantyHandler(
        IWarrantyRepository warranties,
        IReceiptRepository receipts,
        IClock clock,
        IUnitOfWork unitOfWork)
    {
        ArgumentNullException.ThrowIfNull(warranties);
        ArgumentNullException.ThrowIfNull(receipts);
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentNullException.ThrowIfNull(unitOfWork);

        _warranties = warranties;
        _receipts = receipts;
        _clock = clock;
        _unitOfWork = unitOfWork;
    }

    public async Task<Result<WarrantyView>> HandleAsync(
        CreateWarranty request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var receipt = await _receipts
            .FindAsync(request.ReceiptId, request.UserId, cancellationToken)
            .ConfigureAwait(false);

        if (receipt is null)
        {
            return ReceiptErrors.NotFound;
        }

        if (receipt.Status is not (ReceiptStatus.NeedsReview or ReceiptStatus.Confirmed))
        {
            return ReceiptErrors.InvalidState;
        }

        if (request.ReceiptItemId is { } itemId
            && receipt.Items.All(item => item.Id != itemId))
        {
            return ReceiptErrors.InvalidState;
        }

        if ((request.PurchaseDate ?? receipt.TransactionDate?.Value) is not { } purchaseDate)
        {
            return ValidationErrors.Failed;
        }

        var warranty = WarrantyTracking.Create(
            WarrantyTrackingId.New(),
            request.UserId,
            request.ReceiptId,
            request.ReceiptItemId,
            request.ProductName,
            request.WarrantyMonths,
            purchaseDate,
            request.Note);

        _warranties.Add(warranty);

        await _unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        var asOf = DateOnly.FromDateTime(_clock.UtcNow.UtcDateTime);

        return WarrantyView.Of(warranty, asOf);
    }
}
