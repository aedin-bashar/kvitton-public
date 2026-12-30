using FluentValidation;

namespace Kvitton.Application.Admin;

internal sealed class RequeueReceiptValidator : AbstractValidator<RequeueReceipt>
{
    public RequeueReceiptValidator()
    {
        RuleFor(command => command.AdminUserId).NotEmpty();
        RuleFor(command => command.AdminEmail).NotEmpty();
    }
}
