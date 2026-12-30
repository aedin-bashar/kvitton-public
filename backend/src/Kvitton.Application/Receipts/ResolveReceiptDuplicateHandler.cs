using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;

namespace Kvitton.Application.Receipts;

internal sealed class ResolveReceiptDuplicateHandler : IRequestHandler<ResolveReceiptDuplicate, Result>
{
    private readonly IReceiptRepository _receipts;
    private readonly IReceiptDuplicateFlagStore _flags;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IClock _clock;

    public ResolveReceiptDuplicateHandler(
        IReceiptRepository receipts,
        IReceiptDuplicateFlagStore flags,
        IUnitOfWork unitOfWork,
        IClock clock)
    {
        ArgumentNullException.ThrowIfNull(receipts);
        ArgumentNullException.ThrowIfNull(flags);
        ArgumentNullException.ThrowIfNull(unitOfWork);
        ArgumentNullException.ThrowIfNull(clock);

        _receipts = receipts;
        _flags = flags;
        _unitOfWork = unitOfWork;
        _clock = clock;
    }

    public async Task<Result> HandleAsync(
        ResolveReceiptDuplicate request,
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

        var outcome = await _flags
            .ResolveAsync(
                request.Id,
                request.MatchedReceiptId,
                request.Resolution,
                _clock.UtcNow,
                cancellationToken)
            .ConfigureAwait(false);

        if (outcome is DuplicateFlagOutcome.NotFlagged)
        {
            return ReceiptErrors.NotFound;
        }

        if (outcome is DuplicateFlagOutcome.AlreadyResolved)
        {
            return ReceiptErrors.InvalidState;
        }

        await _unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return Result.Success();
    }
}
