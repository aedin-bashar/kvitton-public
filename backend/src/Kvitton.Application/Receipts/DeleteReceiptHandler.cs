using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;

namespace Kvitton.Application.Receipts;

internal sealed class DeleteReceiptHandler : IRequestHandler<DeleteReceipt, Result>
{
    private readonly IReceiptRepository _receipts;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IClock _clock;

    public DeleteReceiptHandler(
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

    public async Task<Result> HandleAsync(
        DeleteReceipt request,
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

        receipt.Delete(_clock.UtcNow);

        await _unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return Result.Success();
    }
}
