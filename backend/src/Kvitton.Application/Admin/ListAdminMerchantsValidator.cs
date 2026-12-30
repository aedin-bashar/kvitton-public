using FluentValidation;
using Kvitton.Domain.Receipts;

namespace Kvitton.Application.Admin;

internal sealed class ListAdminMerchantsValidator : AbstractValidator<ListAdminMerchants>
{
    public ListAdminMerchantsValidator()
    {
        RuleFor(query => query.Page).GreaterThanOrEqualTo(1);

        RuleFor(query => query.PageSize)
            .InclusiveBetween(1, ListAdminMerchants.MaxPageSize);

        RuleFor(query => query.Search)
            .MaximumLength(MerchantName.MaxLength)
            .When(query => query.Search is not null);
    }
}
