using Kvitton.Application.Budgets;
using Kvitton.Application.Common;
using Kvitton.Application.Insights;
using Kvitton.Domain.Budgets;

namespace Kvitton.Application.Tests.Budgets;

internal sealed class FakeBudgetRepository : IBudgetRepository
{
    public List<Budget> Budgets { get; } = [];

    public List<Budget> Added { get; } = [];

    public List<Budget> Removed { get; } = [];

    public void Add(Budget budget)
    {
        Budgets.Add(budget);
        Added.Add(budget);
    }

    public Task<Budget?> FindOwnedAsync(
        BudgetId id,
        Guid userId,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(Budgets.Find(budget => budget.Id == id && budget.UserId == userId));

    public Task<IReadOnlyList<Budget>> ListForAsync(
        Guid userId,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<Budget>>(
            [.. Budgets.Where(budget => budget.UserId == userId)]);

    public void Remove(Budget budget)
    {
        Budgets.Remove(budget);
        Removed.Add(budget);
    }
}

internal sealed class FakeSpendingInsightsReadModel : ISpendingInsightsReadModel
{
    public List<SpendingReceiptRow> Rows { get; } = [];

    public (Guid UserId, DateOnly From, DateOnly To)? LastRead { get; private set; }

    public Task<IReadOnlyList<SpendingReceiptRow>> ReadAsync(
        Guid userId,
        DateOnly from,
        DateOnly to,
        CancellationToken cancellationToken = default)
    {
        LastRead = (userId, from, to);

        IReadOnlyList<SpendingReceiptRow> inRange =
        [
            .. Rows.Where(row => row.Date >= from && row.Date <= to),
        ];

        return Task.FromResult(inRange);
    }

    public Task<DateOnly?> ReadEarliestDateAsync(
        Guid userId,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(Rows.Count == 0 ? null : Rows.Min(row => (DateOnly?)row.Date));

    public Task<IReadOnlyList<MerchantFirstVisit>> ReadMerchantFirstVisitsAsync(
        Guid userId,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<MerchantFirstVisit>>([]);
}

internal sealed class FakeUnitOfWork : IUnitOfWork
{
    public int Saves { get; private set; }

    public Task SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        Saves++;

        return Task.CompletedTask;
    }
}

internal sealed class FakeClock : IClock
{
    public FakeClock(DateTimeOffset now) => UtcNow = now;

    public DateTimeOffset UtcNow { get; set; }
}
