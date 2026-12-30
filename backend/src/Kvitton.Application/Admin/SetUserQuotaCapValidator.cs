using FluentValidation;

namespace Kvitton.Application.Admin;

internal sealed class SetUserQuotaCapValidator : AbstractValidator<SetUserQuotaCap>
{
    public SetUserQuotaCapValidator()
    {
        RuleFor(command => command.AdminUserId).NotEmpty();
        RuleFor(command => command.AdminEmail).NotEmpty();
        RuleFor(command => command.TargetUserId).NotEmpty();

        RuleFor(command => command.CapPages)
            .GreaterThanOrEqualTo(0)
            .When(command => command.CapPages is not null);
    }
}
