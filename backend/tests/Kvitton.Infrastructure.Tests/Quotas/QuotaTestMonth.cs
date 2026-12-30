namespace Kvitton.Infrastructure.Tests.Quotas;

internal static class QuotaTestMonth
{
    // The SQL collection shares a unique period index. Settlement tests start at year 3000.
    private static readonly DateTimeOffset First = new(2500, 1, 15, 12, 0, 0, TimeSpan.Zero);
    private static int _next;

    internal static DateTimeOffset Next() => First.AddMonths(Interlocked.Increment(ref _next) - 1);
}
