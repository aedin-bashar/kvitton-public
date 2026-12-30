namespace Kvitton.Application.Insights;

public interface ISpendingPeriodReader
{
    public Task<SpendingPeriod?> ReadPeriodAsync(Guid userId, CancellationToken cancellationToken);
}
