using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;

namespace Kvitton.Application.Warranties;

internal sealed class UpdateWarrantyHandler : IRequestHandler<UpdateWarranty, Result<WarrantyView>>
{
    private readonly IWarrantyRepository _warranties;
    private readonly IClock _clock;
    private readonly IUnitOfWork _unitOfWork;

    public UpdateWarrantyHandler(
        IWarrantyRepository warranties,
        IClock clock,
        IUnitOfWork unitOfWork)
    {
        ArgumentNullException.ThrowIfNull(warranties);
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentNullException.ThrowIfNull(unitOfWork);

        _warranties = warranties;
        _clock = clock;
        _unitOfWork = unitOfWork;
    }

    public async Task<Result<WarrantyView>> HandleAsync(
        UpdateWarranty request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var warranty = await _warranties
            .FindOwnedAsync(request.Id, request.UserId, cancellationToken)
            .ConfigureAwait(false);

        if (warranty is null)
        {
            return WarrantyErrors.NotFound;
        }

        warranty.Revise(request.ProductName, request.WarrantyMonths, request.Note);

        await _unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        var asOf = DateOnly.FromDateTime(_clock.UtcNow.UtcDateTime);

        return WarrantyView.Of(warranty, asOf);
    }
}
