using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Insights;
using Kvitton.Domain.Receipts;

namespace Kvitton.Application.Budgets;

internal sealed class UpdateBudgetHandler : IRequestHandler<UpdateBudget, Result<BudgetView>>
{
    private readonly IBudgetRepository _budgets;
    private readonly ISpendingInsightsReadModel _receipts;
    private readonly IClock _clock;
    private readonly IUnitOfWork _unitOfWork;

    public UpdateBudgetHandler(
        IBudgetRepository budgets,
        ISpendingInsightsReadModel receipts,
        IClock clock,
        IUnitOfWork unitOfWork)
    {
        ArgumentNullException.ThrowIfNull(budgets);
        ArgumentNullException.ThrowIfNull(receipts);
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentNullException.ThrowIfNull(unitOfWork);

        _budgets = budgets;
        _receipts = receipts;
        _clock = clock;
        _unitOfWork = unitOfWork;
    }

    public async Task<Result<BudgetView>> HandleAsync(
        UpdateBudget request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var budget = await _budgets
            .FindOwnedAsync(request.Id, request.UserId, cancellationToken)
            .ConfigureAwait(false);

        if (budget is null)
        {
            return BudgetErrors.NotFound;
        }

        budget.Revise(
            request.CategoryId,
            request.PeriodType,
            Money.From(request.AmountLimit, budget.CurrencyCode));

        await _unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        var asOf = DateOnly.FromDateTime(_clock.UtcNow.UtcDateTime);

        var progress = await BudgetPeriodSpend
            .ProgressAsync(budget, _receipts, asOf, cancellationToken)
            .ConfigureAwait(false);

        return BudgetView.Of(budget, progress);
    }
}
