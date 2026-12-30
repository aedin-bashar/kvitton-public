using FluentValidation;

namespace Kvitton.Application.Admin;

internal sealed class ListAdminReceiptsValidator : AbstractValidator<ListAdminReceipts>
{
    public ListAdminReceiptsValidator()
    {
        RuleFor(query => query.Page).GreaterThanOrEqualTo(1);

        RuleFor(query => query.PageSize)
            .InclusiveBetween(1, ListAdminReceipts.MaxPageSize);
    }
}
