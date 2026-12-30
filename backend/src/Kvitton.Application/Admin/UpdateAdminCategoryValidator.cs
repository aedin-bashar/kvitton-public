using FluentValidation;
using Kvitton.Application.Categories;
using Kvitton.Domain.Categories;

namespace Kvitton.Application.Admin;

internal sealed class UpdateAdminCategoryValidator : AbstractValidator<UpdateAdminCategory>
{
    public UpdateAdminCategoryValidator()
    {
        RuleFor(command => command.AdminUserId).NotEmpty();
        RuleFor(command => command.AdminEmail).NotEmpty();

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
