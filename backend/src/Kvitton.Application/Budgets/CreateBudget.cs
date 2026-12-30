using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Domain.Budgets;
using Kvitton.Domain.Categories;

namespace Kvitton.Application.Budgets;

public sealed record CreateBudget(
    Guid UserId,
    CategoryId? CategoryId,
    BudgetPeriodType PeriodType,
    decimal AmountLimit,
    string CurrencyCode,
    DateOnly StartDate) : IRequest<Result<BudgetView>>;
