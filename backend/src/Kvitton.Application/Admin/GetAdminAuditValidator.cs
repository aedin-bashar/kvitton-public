using FluentValidation;

namespace Kvitton.Application.Admin;

internal sealed class GetAdminAuditValidator : AbstractValidator<GetAdminAudit>
{
    public GetAdminAuditValidator()
    {
        RuleFor(query => query.Page).GreaterThanOrEqualTo(1);

        RuleFor(query => query.PageSize)
            .InclusiveBetween(1, GetAdminAudit.MaxPageSize);

        RuleFor(query => query.Search)
            .MaximumLength(GetAdminAudit.MaxSearchLength)
            .When(query => query.Search is not null);
    }
}
