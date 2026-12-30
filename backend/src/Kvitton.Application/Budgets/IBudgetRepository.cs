using Kvitton.Domain.Budgets;

namespace Kvitton.Application.Budgets;

public interface IBudgetRepository
{
    public void Add(Budget budget);

    public Task<Budget?> FindOwnedAsync(
        BudgetId id,
        Guid userId,
        CancellationToken cancellationToken = default);

    public Task<IReadOnlyList<Budget>> ListForAsync(
        Guid userId,
        CancellationToken cancellationToken = default);

    public void Remove(Budget budget);
}
