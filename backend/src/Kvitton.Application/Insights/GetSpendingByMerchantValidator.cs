using FluentValidation;

namespace Kvitton.Application.Insights;

internal sealed class GetSpendingByMerchantValidator : AbstractValidator<GetSpendingByMerchant>
{
    public GetSpendingByMerchantValidator()
    {
        RuleFor(query => query.UserId).NotEmpty();

        RuleFor(query => query)
            .Must(query => query.From is null == query.To is null)
            .WithName(nameof(GetSpendingByMerchant.From))
            .WithMessage("Give both from and to, or neither.");

        RuleFor(query => query)
            .Must(query => query.From is not { } from || query.To is not { } to || from <= to)
            .WithName(nameof(GetSpendingByMerchant.To))
            .WithMessage("The period may not end before it starts.");

        RuleFor(query => query.Top)
            .InclusiveBetween(1, GetSpendingByMerchant.MaximumTop);
    }
}
