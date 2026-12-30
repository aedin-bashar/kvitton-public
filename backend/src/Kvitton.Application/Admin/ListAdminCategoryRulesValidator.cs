using FluentValidation;
using Kvitton.Domain.Categories;

namespace Kvitton.Application.Admin;

internal sealed class ListAdminCategoryRulesValidator : AbstractValidator<ListAdminCategoryRules>
{
    public ListAdminCategoryRulesValidator()
    {
        RuleFor(query => query.Page).GreaterThanOrEqualTo(1);

        RuleFor(query => query.PageSize)
            .InclusiveBetween(1, ListAdminCategoryRules.MaxPageSize);

        RuleFor(query => query.Search)
            .MaximumLength(CategoryRule.PatternMaxLength)
            .When(query => query.Search is not null);
    }
}
