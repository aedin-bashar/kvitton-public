using FluentValidation;
using Kvitton.Domain.Receipts;

namespace Kvitton.Application.Budgets;

internal sealed class UpdateBudgetValidator : AbstractValidator<UpdateBudget>
{
    public UpdateBudgetValidator()
    {
        RuleFor(command => command.UserId).NotEmpty();

        RuleFor(command => command.PeriodType).IsInEnum();

        RuleFor(command => command.AmountLimit)
            .GreaterThan(decimal.Zero)
            .LessThanOrEqualTo(CreateBudgetValidator.MaxAmountLimit)
            .Must(HaveAtMostTwoDecimalPlaces)
            .WithMessage("'{PropertyName}' may carry at most two decimal places.");
    }

    private static bool HaveAtMostTwoDecimalPlaces(decimal amount) =>
        decimal.Round(amount, Money.Scale) == amount;
}
