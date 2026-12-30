using FluentValidation;

namespace Kvitton.Application.Admin;

internal sealed class UnlockUserValidator : AbstractValidator<UnlockUser>
{
    public UnlockUserValidator()
    {
        RuleFor(command => command.AdminUserId).NotEmpty();
        RuleFor(command => command.AdminEmail).NotEmpty();
        RuleFor(command => command.TargetUserId).NotEmpty();
    }
}
