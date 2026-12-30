using FluentValidation;

namespace Kvitton.Application.Budgets;

internal sealed class ListBudgetsValidator : AbstractValidator<ListBudgets>
{
    public ListBudgetsValidator()
    {
        RuleFor(query => query.UserId).NotEmpty();
    }
}
