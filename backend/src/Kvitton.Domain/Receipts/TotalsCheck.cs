namespace Kvitton.Domain.Receipts;

public sealed record TotalsCheck
{
    public const decimal Tolerance = 0.01m;

    private static readonly TotalsCheck Unanswerable =
        new(TotalsCheckStatus.NotCheckable, expectedTotal: null, difference: null);

    private TotalsCheck(TotalsCheckStatus status, Money? expectedTotal, Money? difference)
    {
        Status = status;
        ExpectedTotal = expectedTotal;
        Difference = difference;
    }

    public TotalsCheckStatus Status { get; }

    public Money? ExpectedTotal { get; }

    public Money? Difference { get; }

    public static TotalsCheck Of(Money? subtotal, Money? totalTax, Money? tip, Money? total)
    {
        if (subtotal is null || totalTax is null || total is null)
        {
            return Unanswerable;
        }

        var expectedTotal = subtotal + totalTax;

        if (tip is not null)
        {
            expectedTotal += tip;
        }

        var difference = total - expectedTotal;

        return new TotalsCheck(
            Math.Abs(difference.Amount) <= Tolerance
                ? TotalsCheckStatus.Consistent
                : TotalsCheckStatus.Inconsistent,
            expectedTotal,
            difference);
    }
}
