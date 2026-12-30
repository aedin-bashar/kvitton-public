using Kvitton.Application.Common;

namespace Kvitton.Application.Budgets;

public static class BudgetErrors
{
    public static Error NotFound { get; } = Error.From("budget.not_found");
}
