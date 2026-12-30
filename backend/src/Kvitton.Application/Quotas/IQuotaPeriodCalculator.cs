namespace Kvitton.Application.Quotas;

public interface IQuotaPeriodCalculator
{
    public string PeriodKeyAt(DateTimeOffset instant);

    public DateTimeOffset PeriodStartUtc(string periodKey);

    public DateTimeOffset PeriodEndUtc(string periodKey);

    public DateTimeOffset NextRenewalAtUtc(DateTimeOffset instant);
}
