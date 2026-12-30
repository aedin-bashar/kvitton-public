using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;

namespace Kvitton.Application.Returns;

internal sealed class ListOpenReturnsHandler
    : IRequestHandler<ListOpenReturns, Result<IReadOnlyList<OpenReturnView>>>
{
    private readonly IOpenReturnsReadModel _returns;
    private readonly IClock _clock;

    public ListOpenReturnsHandler(IOpenReturnsReadModel returns, IClock clock)
    {
        ArgumentNullException.ThrowIfNull(returns);
        ArgumentNullException.ThrowIfNull(clock);

        _returns = returns;
        _clock = clock;
    }

    public async Task<Result<IReadOnlyList<OpenReturnView>>> HandleAsync(
        ListOpenReturns request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var asOf = DateOnly.FromDateTime(_clock.UtcNow.UtcDateTime);

        var rows = await _returns
            .ReadOpenAsync(request.UserId, asOf, cancellationToken)
            .ConfigureAwait(false);

        IReadOnlyList<OpenReturnView> views = [.. rows.Select(row => OpenReturnView.Of(row, asOf))];

        return Result<IReadOnlyList<OpenReturnView>>.Success(views);
    }
}
