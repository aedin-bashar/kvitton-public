using System.Collections.Concurrent;
using Kvitton.Application.Admin;

namespace Kvitton.Infrastructure.BackgroundProcessing;

public sealed class WorkerHeartbeatRegistry : IWorkerHeartbeatRegistry
{
    private readonly ConcurrentDictionary<string, WorkerHeartbeat> _beats = new(StringComparer.Ordinal);
    private readonly TimeProvider _time;

    public WorkerHeartbeatRegistry(TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(time);

        _time = time;
        StartedAtUtc = time.GetUtcNow();
    }

    public DateTimeOffset StartedAtUtc { get; }

    public void Record(string worker, bool succeeded)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(worker);

        _beats[worker] = new WorkerHeartbeat(worker, _time.GetUtcNow(), succeeded);
    }

    public IReadOnlyList<WorkerHeartbeat> Snapshot() => [.. _beats.Values];
}
