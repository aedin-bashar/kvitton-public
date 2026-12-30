using FluentValidation;

namespace Kvitton.Application.Insights;

internal sealed class GetPlacesInsightsValidator : AbstractValidator<GetPlacesInsights>
{
    public GetPlacesInsightsValidator()
    {
        RuleFor(query => query.UserId).NotEmpty();
        RuleFor(query => query).Must(query => (query.From is null) == (query.To is null))
            .WithMessage("Give both from and to, or neither.");
        RuleFor(query => query).Must(query => query.From is null || query.To is null || query.From <= query.To)
            .WithMessage("The period may not end before it starts.");
    }
}
