using FluentValidation;
using Kvitton.Domain.Receipts;

namespace Kvitton.Application.Insights;

internal sealed class GetItemPriceHistoryValidator : AbstractValidator<GetItemPriceHistory>
{
    public GetItemPriceHistoryValidator()
    {
        RuleFor(query => query.UserId).NotEmpty();
        RuleFor(query => query).Must(query => (query.From is null) == (query.To is null))
            .WithMessage("Give both from and to, or neither.");
        RuleFor(query => query).Must(query => query.From is null || query.To is null || query.From <= query.To)
            .WithMessage("The period may not end before it starts.");

        RuleFor(query => query.NormalisedName)
            .NotEmpty()
            .MaximumLength(NormalisedItemName.MaxLength);
    }
}
