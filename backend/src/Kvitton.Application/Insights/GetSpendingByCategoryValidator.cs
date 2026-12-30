using FluentValidation;

namespace Kvitton.Application.Insights;

internal sealed class GetSpendingByCategoryValidator : AbstractValidator<GetSpendingByCategory>
{
    public GetSpendingByCategoryValidator()
    {
        RuleFor(query => query.UserId).NotEmpty();

        RuleFor(query => query)
            .Must(query => query.From is null == query.To is null)
            .WithName(nameof(GetSpendingByCategory.From))
            .WithMessage("Give both from and to, or neither.");

        RuleFor(query => query)
            .Must(query => query.From is not { } from || query.To is not { } to || from <= to)
            .WithName(nameof(GetSpendingByCategory.To))
            .WithMessage("The period may not end before it starts.");

        RuleFor(query => query)
            .Must(query => query.From is not { } from || from > DateOnly.MinValue)
            .WithName(nameof(GetSpendingByCategory.From))
            .WithMessage("A period cannot start on the first day the calendar has.");
    }
}
