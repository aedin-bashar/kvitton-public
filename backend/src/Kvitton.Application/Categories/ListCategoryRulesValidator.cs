using FluentValidation;

namespace Kvitton.Application.Categories;

internal sealed class ListCategoryRulesValidator : AbstractValidator<ListCategoryRules>
{
    public ListCategoryRulesValidator()
    {
        RuleFor(query => query.UserId).NotEmpty();
    }
}
