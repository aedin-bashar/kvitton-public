using FluentValidation;

namespace Kvitton.Application.Admin;

internal sealed class GrantUserBonusPagesValidator : AbstractValidator<GrantUserBonusPages>
{
    public GrantUserBonusPagesValidator()
    {
        RuleFor(command => command.AdminUserId).NotEmpty();
        RuleFor(command => command.AdminEmail).NotEmpty();
        RuleFor(command => command.TargetUserId).NotEmpty();
        RuleFor(command => command.Pages).GreaterThan(0);
    }
}
