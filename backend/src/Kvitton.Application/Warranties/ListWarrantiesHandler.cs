using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;

namespace Kvitton.Application.Warranties;

internal sealed class ListWarrantiesHandler
    : IRequestHandler<ListWarranties, Result<IReadOnlyList<WarrantyView>>>
{
    private readonly IWarrantyRepository _warranties;
    private readonly IClock _clock;

    public ListWarrantiesHandler(IWarrantyRepository warranties, IClock clock)
    {
        ArgumentNullException.ThrowIfNull(warranties);
        ArgumentNullException.ThrowIfNull(clock);

        _warranties = warranties;
        _clock = clock;
    }

    public async Task<Result<IReadOnlyList<WarrantyView>>> HandleAsync(
        ListWarranties request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var asOf = DateOnly.FromDateTime(_clock.UtcNow.UtcDateTime);

        var warranties = await _warranties
            .ListForAsync(request.UserId, cancellationToken)
            .ConfigureAwait(false);

        IReadOnlyList<WarrantyView> views =
        [
            .. warranties.Select(warranty => WarrantyView.Of(warranty, asOf)),
        ];

        return Result<IReadOnlyList<WarrantyView>>.Success(views);
    }
}
