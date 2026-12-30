using FluentValidation;
using Kvitton.Domain.Receipts;

namespace Kvitton.Application.Budgets;

internal sealed class CreateBudgetValidator : AbstractValidator<CreateBudget>
{
    internal const decimal MaxAmountLimit = 1_000_000_000_000m;

    internal const string CurrencyCodePattern = "^[A-Za-z]{3}$";

    public CreateBudgetValidator()
    {
        RuleFor(command => command.UserId).NotEmpty();

        RuleFor(command => command.PeriodType).IsInEnum();

        RuleFor(command => command.AmountLimit)
            .GreaterThan(decimal.Zero)
            .LessThanOrEqualTo(MaxAmountLimit)
            .Must(HaveAtMostTwoDecimalPlaces)
            .WithMessage("'{PropertyName}' may carry at most two decimal places.");

        RuleFor(command => command.CurrencyCode)
            .NotEmpty()
            .Matches(CurrencyCodePattern);

        RuleFor(command => command.StartDate).NotEqual(default(DateOnly));
    }

    private static bool HaveAtMostTwoDecimalPlaces(decimal amount) =>
        decimal.Round(amount, Money.Scale) == amount;
}
