using FluentValidation;

namespace Kvitton.Application.Admin;

internal sealed class ListAdminProcessingAttemptsValidator
    : AbstractValidator<ListAdminProcessingAttempts>
{
    public ListAdminProcessingAttemptsValidator()
    {
        RuleFor(query => query.Page).GreaterThanOrEqualTo(1);

        RuleFor(query => query.PageSize)
            .InclusiveBetween(1, ListAdminProcessingAttempts.MaxPageSize);

        RuleFor(query => query)
            .Must(query =>
                query.FromUtc is not { } from || query.ToUtc is not { } to || from <= to)
            .WithMessage("from must not be after to.");
    }
}
