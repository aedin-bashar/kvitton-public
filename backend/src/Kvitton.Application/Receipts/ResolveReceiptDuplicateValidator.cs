using FluentValidation;

namespace Kvitton.Application.Receipts;

internal sealed class ResolveReceiptDuplicateValidator : AbstractValidator<ResolveReceiptDuplicate>
{
    public ResolveReceiptDuplicateValidator()
    {
        RuleFor(command => command.UserId).NotEmpty();

        RuleFor(command => command.Resolution)
            .IsInEnum()
            .NotEqual(DuplicateResolution.Pending);
    }
}
