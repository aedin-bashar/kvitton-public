using FluentValidation;

namespace Kvitton.Application.Admin;

internal sealed class LockUserValidator : AbstractValidator<LockUser>
{
    public LockUserValidator()
    {
        RuleFor(command => command.AdminUserId).NotEmpty();
        RuleFor(command => command.AdminEmail).NotEmpty();
        RuleFor(command => command.TargetUserId).NotEmpty();
    }
}
