using FluentValidation;

namespace Kvitton.Application.Admin;

internal sealed class SendAdminTestEmailValidator : AbstractValidator<SendAdminTestEmail>
{
    public SendAdminTestEmailValidator()
    {
        RuleFor(command => command.AdminUserId).NotEmpty();
        RuleFor(command => command.AdminEmail).NotEmpty();
    }
}
