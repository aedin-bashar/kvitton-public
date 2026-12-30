using FluentValidation;
using Kvitton.Domain.Categories;

namespace Kvitton.Application.Admin;

internal sealed class UpdateAdminCategoryRuleValidator : AbstractValidator<UpdateAdminCategoryRule>
{
    public UpdateAdminCategoryRuleValidator()
    {
        RuleFor(command => command.AdminUserId).NotEmpty();
        RuleFor(command => command.AdminEmail).NotEmpty();

        RuleFor(command => command.Pattern)
            .NotEmpty()
            .MaximumLength(CategoryRule.PatternMaxLength);

        RuleFor(command => command.Priority).GreaterThanOrEqualTo(0);
    }
}
