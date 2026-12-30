using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;

namespace Kvitton.Application.Admin;

internal sealed class GetAdminHealthHandler : IRequestHandler<GetAdminHealth, Result<AdminHealthView>>
{
    private const int MaxLargestTables = 10;

    private readonly IAdminHealthReadModel _readModel;
    private readonly IWorkerHeartbeatRegistry _heartbeats;
    private readonly IClock _clock;

    public GetAdminHealthHandler(
        IAdminHealthReadModel readModel,
        IWorkerHeartbeatRegistry heartbeats,
        IClock clock)
    {
        ArgumentNullException.ThrowIfNull(readModel);
        ArgumentNullException.ThrowIfNull(heartbeats);
        ArgumentNullException.ThrowIfNull(clock);

        _readModel = readModel;
        _heartbeats = heartbeats;
        _clock = clock;
    }

    public async Task<Result<AdminHealthView>> HandleAsync(
        GetAdminHealth request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var nowUtc = _clock.UtcNow;

        var data = await _readModel.ReadAsync(cancellationToken).ConfigureAwait(false);

        var database = data.Database.LargestTables.Count <= MaxLargestTables
            ? data.Database
            : data.Database with { LargestTables = [.. data.Database.LargestTables.Take(MaxLargestTables)] };

        return new AdminHealthView(
            nowUtc,
            _heartbeats.StartedAtUtc,
            nowUtc - _heartbeats.StartedAtUtc,
            database,
            AdminWorkerHeartbeatSnapshot.Build(_heartbeats, nowUtc),
            data.Migrations,
            data.AnalysisProvider);
    }
}
