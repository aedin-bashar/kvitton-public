using FluentValidation;

namespace Kvitton.Application.Categories;

internal sealed class ListCategoriesValidator : AbstractValidator<ListCategories>
{
    public ListCategoriesValidator()
    {
        RuleFor(query => query.UserId).NotEmpty();
    }
}
