using Kvitton.Domain.Common;

namespace Kvitton.Domain.Quotas;

public sealed class UserQuotaUsage : AggregateRoot<Guid>
{
    private UserQuotaUsage()
    {
        PeriodKey = string.Empty;
    }

    private UserQuotaUsage(Guid id, Guid userId, string periodKey, DateTimeOffset openedAtUtc)
        : base(id)
    {
        if (userId == Guid.Empty)
        {
            throw new ArgumentException("Quota usage must belong to a user.", nameof(userId));
        }

        UserId = userId;
        PeriodKey = QuotaPeriodKey.Require(periodKey, nameof(periodKey));
        UpdatedAtUtc = Normalise(openedAtUtc);
    }

    public Guid UserId { get; private set; }

    public string PeriodKey { get; private set; }

    public int PagesUsed { get; private set; }

    public int PagesReserved { get; private set; }

    public int? CapOverride { get; private set; }

    public int BonusPages { get; private set; }

    public DateTimeOffset UpdatedAtUtc { get; private set; }

    public static UserQuotaUsage Open(
        Guid id,
        Guid userId,
        string periodKey,
        DateTimeOffset openedAtUtc) =>
        new(id, userId, periodKey, openedAtUtc);

    public int EffectiveCap(int defaultMonthlyPages)
    {
        if (defaultMonthlyPages < 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(defaultMonthlyPages),
                defaultMonthlyPages,
                "The default monthly allowance cannot be negative.");
        }

        return (CapOverride ?? defaultMonthlyPages) + BonusPages;
    }

    public int AvailablePages(int defaultMonthlyPages) =>
        Math.Max(0, EffectiveCap(defaultMonthlyPages) - PagesUsed - PagesReserved);

    public bool TryReserve(int pages, int defaultMonthlyPages, DateTimeOffset nowUtc)
    {
        RequirePositive(pages);

        if (PagesUsed + PagesReserved + pages > EffectiveCap(defaultMonthlyPages))
        {
            return false;
        }

        PagesReserved += pages;
        UpdatedAtUtc = Normalise(nowUtc);

        return true;
    }

    public void ReserveWithoutLimit(int pages, DateTimeOffset nowUtc)
    {
        RequirePositive(pages);

        PagesReserved += pages;
        UpdatedAtUtc = Normalise(nowUtc);
    }

    public void CompleteReservation(int pages, DateTimeOffset nowUtc)
    {
        ReleaseHeld(pages, nameof(CompleteReservation));

        PagesUsed += pages;
        UpdatedAtUtc = Normalise(nowUtc);
    }

    public void ReleaseReservation(int pages, DateTimeOffset nowUtc)
    {
        ReleaseHeld(pages, nameof(ReleaseReservation));

        UpdatedAtUtc = Normalise(nowUtc);
    }

    public void OverrideCap(int? pages, DateTimeOffset nowUtc)
    {
        if (pages is < 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(pages),
                pages,
                "A monthly allowance cannot be negative. Pass null to use the default.");
        }

        CapOverride = pages;
        UpdatedAtUtc = Normalise(nowUtc);
    }

    public void GrantBonusPages(int pages, DateTimeOffset nowUtc)
    {
        if (pages < 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(pages),
                pages,
                "A bonus grant cannot be negative. Lower the cap instead.");
        }

        BonusPages += pages;
        UpdatedAtUtc = Normalise(nowUtc);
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

        if (pages > PagesReserved)
        {
            throw new QuotaLedgerException(
                $"User {UserId} holds {PagesReserved} reserved page(s) in {PeriodKey} and "
                + $"{trigger}() was asked to settle {pages}.");
        }

        PagesReserved -= pages;
    }
}
