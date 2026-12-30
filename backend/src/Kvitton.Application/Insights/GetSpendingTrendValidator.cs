using FluentValidation;

namespace Kvitton.Application.Insights;

internal sealed class GetSpendingTrendValidator : AbstractValidator<GetSpendingTrend>
{
    public GetSpendingTrendValidator()
    {
        RuleFor(query => query.UserId).NotEmpty();
        RuleFor(query => query.EndDate)
            .Must(date => date is null || (date >= new DateOnly(1900, 1, 1) && date <= new DateOnly(9998, 12, 31)))
            .WithMessage("The trend anchor must be between 1900 and 9998.");

        RuleFor(query => query.StartDate)
            .Must((query, start) => start is null || (query.EndDate is { } end
                && start >= new DateOnly(1900, 1, 1) && start <= end && end.Year - start.Value.Year <= 200))
            .WithMessage("Supply an ordered trend range starting in 1900 or later and spanning at most 200 years.");

        RuleFor(query => query.Granularity).IsInEnum();

        RuleFor(query => query.Periods)
            .InclusiveBetween(1, GetSpendingTrend.MaximumPeriods)
            .WithMessage($"Ask for between 1 and {GetSpendingTrend.MaximumPeriods} periods.");
    }
}
