using Kvitton.Domain.Common;

namespace Kvitton.Domain.Quotas;

public sealed class AnalysisQuotaPeriod : AggregateRoot<Guid>
{
    private AnalysisQuotaPeriod()
    {
        PeriodKey = string.Empty;
    }

    private AnalysisQuotaPeriod(Guid id, string periodKey, int limitPages, DateTimeOffset openedAtUtc)
        : base(id)
    {
        if (limitPages < 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(limitPages),
                limitPages,
                "A quota period cannot allow a negative number of pages.");
        }

        PeriodKey = QuotaPeriodKey.Require(periodKey, nameof(periodKey));
        LimitPages = limitPages;
        CreatedAtUtc = Normalise(openedAtUtc);
        UpdatedAtUtc = CreatedAtUtc;
    }

    public string PeriodKey { get; private set; }

    public int LimitPages { get; private set; }

    public int ReservedPages { get; private set; }

    public int CompletedPages { get; private set; }

    public bool ProviderReportedExhausted { get; private set; }

    public DateTimeOffset? ProviderExhaustedAtUtc { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public DateTimeOffset UpdatedAtUtc { get; private set; }

    public int AvailablePages =>
        ProviderReportedExhausted ? 0 : Math.Max(0, LimitPages - CompletedPages - ReservedPages);

    public static AnalysisQuotaPeriod Open(
        Guid id,
        string periodKey,
        int limitPages,
        DateTimeOffset openedAtUtc) =>
        new(id, periodKey, limitPages, openedAtUtc);

    public bool TryReserve(int pages, DateTimeOffset nowUtc)
    {
        RequirePositive(pages);

        if (ProviderReportedExhausted || CompletedPages + ReservedPages + pages > LimitPages)
        {
            return false;
        }

        ReservedPages += pages;
        UpdatedAtUtc = Normalise(nowUtc);

        return true;
    }

    public void ReserveWithoutLimit(int pages, DateTimeOffset nowUtc)
    {
        RequirePositive(pages);

        ReservedPages += pages;
        UpdatedAtUtc = Normalise(nowUtc);
    }

    public void CompleteReservation(int pages, DateTimeOffset nowUtc)
    {
        ReleaseHeld(pages, nameof(CompleteReservation));

        CompletedPages += pages;
        UpdatedAtUtc = Normalise(nowUtc);
    }

    public void ReleaseReservation(int pages, DateTimeOffset nowUtc)
    {
        ReleaseHeld(pages, nameof(ReleaseReservation));

        UpdatedAtUtc = Normalise(nowUtc);
    }

    public void RecordProviderExhaustion(DateTimeOffset nowUtc)
    {
        if (ProviderReportedExhausted)
        {
            return;
        }

        ProviderReportedExhausted = true;
        ProviderExhaustedAtUtc = Normalise(nowUtc);
        UpdatedAtUtc = ProviderExhaustedAtUtc.Value;
    }

    private static void RequirePositive(int pages)
    {
        if (pages < 1)
        {
            throw new ArgumentOutOfRangeException(
                nameof(pages),
                pages,
                "A reservation is for at least one page.");
        }
    }

    private static DateTimeOffset Normalise(DateTimeOffset instant) => instant.ToUniversalTime();

    private void ReleaseHeld(int pages, string trigger)
    {
        RequirePositive(pages);

        if (pages > ReservedPages)
        {
            throw new QuotaLedgerException(
                $"Quota period {PeriodKey} holds {ReservedPages} reserved page(s) and "
                + $"{trigger}() was asked to settle {pages}.");
        }

        ReservedPages -= pages;
    }
}
