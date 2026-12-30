using FluentValidation;
using Kvitton.Application.Identity;

namespace Kvitton.Application.Admin;

internal sealed class SetUserRolesValidator : AbstractValidator<SetUserRoles>
{
    public SetUserRolesValidator()
    {
        RuleFor(command => command.AdminUserId).NotEmpty();
        RuleFor(command => command.AdminEmail).NotEmpty();
        RuleFor(command => command.TargetUserId).NotEmpty();

        RuleFor(command => command.Roles).NotNull();

        RuleForEach(command => command.Roles)
            .Must(role => KvittonRoles.All.Contains(role, StringComparer.Ordinal))
            .When(command => command.Roles is not null);

        RuleFor(command => command.Roles)
            .Must(roles => roles.Distinct(StringComparer.Ordinal).Count() == roles.Count)
            .When(command => command.Roles is not null);
    }
}
