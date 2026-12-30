namespace Kvitton.Application.Admin;

internal static class AdminWorkerHeartbeatSnapshot
{
    public static IReadOnlyList<AdminDashboardWorker> Build(
        IWorkerHeartbeatRegistry heartbeats,
        DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(heartbeats);

        var beats = heartbeats.Snapshot().ToDictionary(beat => beat.Worker);

        return WorkerNames.All
            .Select(name =>
            {
                if (!beats.TryGetValue(name, out var beat))
                {
                    return new AdminDashboardWorker(name, null, null, null);
                }

                var since = (long)Math.Max(0, (nowUtc - beat.LastRunAtUtc).TotalSeconds);

                return new AdminDashboardWorker(name, beat.LastRunAtUtc, beat.LastRunSucceeded, since);
            })
            .ToArray();
    }
}
