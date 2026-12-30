using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Domain.Budgets;

namespace Kvitton.Application.Budgets;

public sealed record DeleteBudget(Guid UserId, BudgetId Id) : IRequest<Result>;
