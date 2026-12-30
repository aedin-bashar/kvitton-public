using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;

namespace Kvitton.Application.Warranties;

internal sealed class DeleteWarrantyHandler : IRequestHandler<DeleteWarranty, Result>
{
    private readonly IWarrantyRepository _warranties;
    private readonly IUnitOfWork _unitOfWork;

    public DeleteWarrantyHandler(IWarrantyRepository warranties, IUnitOfWork unitOfWork)
    {
        ArgumentNullException.ThrowIfNull(warranties);
        ArgumentNullException.ThrowIfNull(unitOfWork);

        _warranties = warranties;
        _unitOfWork = unitOfWork;
    }

    public async Task<Result> HandleAsync(DeleteWarranty request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var warranty = await _warranties
            .FindOwnedAsync(request.Id, request.UserId, cancellationToken)
            .ConfigureAwait(false);

        if (warranty is null)
        {
            return Result.Success();
        }

        _warranties.Remove(warranty);

        await _unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return Result.Success();
    }
}
