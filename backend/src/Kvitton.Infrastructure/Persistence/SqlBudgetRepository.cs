using Kvitton.Application.Budgets;
using Kvitton.Domain.Budgets;
using Microsoft.EntityFrameworkCore;

namespace Kvitton.Infrastructure.Persistence;

public sealed class SqlBudgetRepository : IBudgetRepository
{
    private readonly KvittonDbContext _context;

    public SqlBudgetRepository(KvittonDbContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        _context = context;
    }

    public void Add(Budget budget) => _context.Budgets.Add(budget);

    public async Task<Budget?> FindOwnedAsync(
        BudgetId id,
        Guid userId,
        CancellationToken cancellationToken = default) =>
        await _context.Budgets

            .Where(budget => budget.Id == id && budget.UserId == userId)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<IReadOnlyList<Budget>> ListForAsync(
        Guid userId,
        CancellationToken cancellationToken = default) =>
        await _context.Budgets
            .AsNoTracking()
            .Where(budget => budget.UserId == userId)
            .OrderBy(budget => budget.StartDate)
            .ThenBy(budget => budget.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public void Remove(Budget budget) => _context.Budgets.Remove(budget);
}
