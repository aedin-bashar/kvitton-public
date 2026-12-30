using FluentValidation;

namespace Kvitton.Application.Admin;

internal sealed class ListAdminUsersValidator : AbstractValidator<ListAdminUsers>
{
    public ListAdminUsersValidator()
    {
        RuleFor(query => query.Page).GreaterThanOrEqualTo(1);

        RuleFor(query => query.PageSize)
            .InclusiveBetween(1, ListAdminUsers.MaxPageSize);

        RuleFor(query => query.Search)
            .MaximumLength(ListAdminUsers.MaxSearchLength)
            .When(query => query.Search is not null);
    }
}
