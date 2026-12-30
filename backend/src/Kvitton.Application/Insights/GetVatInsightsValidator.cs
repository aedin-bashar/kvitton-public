using FluentValidation;

namespace Kvitton.Application.Insights;

internal sealed class GetVatInsightsValidator : AbstractValidator<GetVatInsights>
{
    public GetVatInsightsValidator()
    {
        RuleFor(query => query.UserId).NotEmpty();

        RuleFor(query => query)
            .Must(query => query.From is null == query.To is null)
            .WithName(nameof(GetVatInsights.From))
            .WithMessage("Give both from and to, or neither.");

        RuleFor(query => query)
            .Must(query => query.From is not { } from || query.To is not { } to || from <= to)
            .WithName(nameof(GetVatInsights.To))
            .WithMessage("The period may not end before it starts.");
    }
}
