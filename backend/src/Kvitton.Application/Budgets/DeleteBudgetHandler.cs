using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;

namespace Kvitton.Application.Budgets;

internal sealed class DeleteBudgetHandler : IRequestHandler<DeleteBudget, Result>
{
    private readonly IBudgetRepository _budgets;
    private readonly IUnitOfWork _unitOfWork;

    public DeleteBudgetHandler(IBudgetRepository budgets, IUnitOfWork unitOfWork)
    {
        ArgumentNullException.ThrowIfNull(budgets);
        ArgumentNullException.ThrowIfNull(unitOfWork);

        _budgets = budgets;
        _unitOfWork = unitOfWork;
    }

    public async Task<Result> HandleAsync(DeleteBudget request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var budget = await _budgets
            .FindOwnedAsync(request.Id, request.UserId, cancellationToken)
            .ConfigureAwait(false);

        if (budget is null)
        {
            return Result.Success();
        }

        _budgets.Remove(budget);

        await _unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return Result.Success();
    }
}
