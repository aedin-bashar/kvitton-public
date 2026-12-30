using FluentValidation;

namespace Kvitton.Application.Admin;

internal sealed class DeleteAdminCategoryRuleValidator : AbstractValidator<DeleteAdminCategoryRule>
{
    public DeleteAdminCategoryRuleValidator()
    {
        RuleFor(command => command.AdminUserId).NotEmpty();
        RuleFor(command => command.AdminEmail).NotEmpty();
    }
}
