using FluentValidation;
using Kvitton.Domain.Categories;

namespace Kvitton.Application.Categories;

internal sealed class UpdateCategoryValidator : AbstractValidator<UpdateCategory>
{
    public UpdateCategoryValidator()
    {
        RuleFor(command => command.UserId).NotEmpty();

        RuleFor(command => command.NameSv)
            .NotEmpty()
            .MaximumLength(Category.NameMaxLength);

        RuleFor(command => command.NameEn)
            .NotEmpty()
            .MaximumLength(Category.NameMaxLength);

        RuleFor(command => command.IconName)
            .NotEmpty()
            .MaximumLength(Category.IconNameMaxLength);

        RuleFor(command => command.ColorHex)
            .NotEmpty()
            .Matches(CreateCategoryValidator.ColorHexPattern);
    }
}
