using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;

namespace Kvitton.Application.Budgets;

public sealed record ListBudgets(Guid UserId) : IRequest<Result<IReadOnlyList<BudgetView>>>;
