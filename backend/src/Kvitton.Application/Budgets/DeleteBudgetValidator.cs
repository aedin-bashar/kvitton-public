using FluentValidation;

namespace Kvitton.Application.Budgets;

internal sealed class DeleteBudgetValidator : AbstractValidator<DeleteBudget>
{
    public DeleteBudgetValidator()
    {
        RuleFor(command => command.UserId).NotEmpty();
    }
}
