using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Insights;

namespace Kvitton.Application.Budgets;

internal sealed class ListBudgetsHandler
    : IRequestHandler<ListBudgets, Result<IReadOnlyList<BudgetView>>>
{
    private readonly IBudgetRepository _budgets;
    private readonly ISpendingInsightsReadModel _receipts;
    private readonly IClock _clock;

    public ListBudgetsHandler(
        IBudgetRepository budgets,
        ISpendingInsightsReadModel receipts,
        IClock clock)
    {
        ArgumentNullException.ThrowIfNull(budgets);
        ArgumentNullException.ThrowIfNull(receipts);
        ArgumentNullException.ThrowIfNull(clock);

        _budgets = budgets;
        _receipts = receipts;
        _clock = clock;
    }

    public async Task<Result<IReadOnlyList<BudgetView>>> HandleAsync(
        ListBudgets request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var asOf = DateOnly.FromDateTime(_clock.UtcNow.UtcDateTime);

        var budgets = await _budgets
            .ListForAsync(request.UserId, cancellationToken)
            .ConfigureAwait(false);

        var ordered = budgets
            .OrderBy(budget => budget.CategoryId is null ? 0 : 1)
            .ThenBy(budget => budget.StartDate)
            .ThenBy(budget => budget.Id.Value);

        var views = new List<BudgetView>(budgets.Count);

        foreach (var budget in ordered)
        {
            var progress = await BudgetPeriodSpend
                .ProgressAsync(budget, _receipts, asOf, cancellationToken)
                .ConfigureAwait(false);

            views.Add(BudgetView.Of(budget, progress));
        }

        return Result<IReadOnlyList<BudgetView>>.Success(views);
    }
}
