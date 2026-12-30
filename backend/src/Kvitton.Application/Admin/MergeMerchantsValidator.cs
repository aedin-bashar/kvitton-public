using FluentValidation;

namespace Kvitton.Application.Admin;

internal sealed class MergeMerchantsValidator : AbstractValidator<MergeMerchants>
{
    public MergeMerchantsValidator()
    {
        RuleFor(command => command.AdminUserId).NotEmpty();
        RuleFor(command => command.AdminEmail).NotEmpty();

        RuleFor(command => command.DuplicateId)
            .Must((command, duplicateId) => duplicateId != command.SurvivorId)
            .WithMessage("A merchant cannot be merged into itself.");
    }
}
