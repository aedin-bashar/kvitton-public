using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Insights;
using Kvitton.Domain.Budgets;
using Kvitton.Domain.Receipts;

namespace Kvitton.Application.Budgets;

internal sealed class CreateBudgetHandler : IRequestHandler<CreateBudget, Result<BudgetView>>
{
    private readonly IBudgetRepository _budgets;
    private readonly ISpendingInsightsReadModel _receipts;
    private readonly IClock _clock;
    private readonly IUnitOfWork _unitOfWork;

    public CreateBudgetHandler(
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
        CreateBudget request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var budget = Budget.Create(
            BudgetId.New(),
            request.UserId,
            request.CategoryId,
            request.PeriodType,
            Money.From(request.AmountLimit, request.CurrencyCode),
            request.StartDate);

        _budgets.Add(budget);

        await _unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        var asOf = DateOnly.FromDateTime(_clock.UtcNow.UtcDateTime);

        var progress = await BudgetPeriodSpend
            .ProgressAsync(budget, _receipts, asOf, cancellationToken)
            .ConfigureAwait(false);

        return BudgetView.Of(budget, progress);
    }
}
