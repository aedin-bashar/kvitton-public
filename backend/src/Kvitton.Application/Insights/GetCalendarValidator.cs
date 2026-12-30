using FluentValidation;

namespace Kvitton.Application.Insights;

internal sealed class GetCalendarValidator : AbstractValidator<GetCalendar>
{
    public GetCalendarValidator()
    {
        RuleFor(query => query.UserId).NotEmpty();

        RuleFor(query => query)
            .Must(query => query.Year is null == query.Month is null)
            .WithName(nameof(GetCalendar.Year))
            .WithMessage("Give both year and month, or neither.");

        RuleFor(query => query.Year)
            .InclusiveBetween(DateOnly.MinValue.Year, DateOnly.MaxValue.Year)
            .When(query => query.Year is not null)
            .WithMessage(
                $"year must be between {DateOnly.MinValue.Year} and {DateOnly.MaxValue.Year}.");

        RuleFor(query => query.Month)
            .InclusiveBetween(1, 12)
            .When(query => query.Month is not null)
            .WithMessage("month must be between 1 and 12.");
    }
}
