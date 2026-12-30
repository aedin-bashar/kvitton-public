using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Domain.Budgets;
using Kvitton.Domain.Categories;

namespace Kvitton.Application.Budgets;

public sealed record UpdateBudget(
    Guid UserId,
    BudgetId Id,
    CategoryId? CategoryId,
    BudgetPeriodType PeriodType,
    decimal AmountLimit) : IRequest<Result<BudgetView>>;
