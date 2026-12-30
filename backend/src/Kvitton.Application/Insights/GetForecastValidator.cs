using FluentValidation;

namespace Kvitton.Application.Insights;

internal sealed class GetForecastValidator : AbstractValidator<GetForecast>
{
    public GetForecastValidator()
    {
        RuleFor(query => query.UserId).NotEmpty();
    }
}
