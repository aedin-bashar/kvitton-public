using FluentValidation;

namespace Kvitton.Application.Categories;

internal sealed class DeleteCategoryRuleValidator : AbstractValidator<DeleteCategoryRule>
{
    public DeleteCategoryRuleValidator()
    {
        RuleFor(command => command.UserId).NotEmpty();
    }
}
