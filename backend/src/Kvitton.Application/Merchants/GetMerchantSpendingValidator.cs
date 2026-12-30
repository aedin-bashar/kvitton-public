using FluentValidation;

namespace Kvitton.Application.Merchants;

internal sealed class GetMerchantSpendingValidator : AbstractValidator<GetMerchantSpending>
{
    public GetMerchantSpendingValidator()
    {
        RuleFor(query => query.UserId).NotEmpty();
        RuleFor(query => query).Must(query => (query.From is null) == (query.To is null))
            .WithMessage("Give both from and to, or neither.");
        RuleFor(query => query).Must(query => query.From is null || query.To is null || query.From <= query.To)
            .WithMessage("The period may not end before it starts.");
    }
}
