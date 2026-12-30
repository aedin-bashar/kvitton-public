using FluentValidation;

namespace Kvitton.Application.Receipts;

internal sealed class DeleteReceiptValidator : AbstractValidator<DeleteReceipt>
{
    public DeleteReceiptValidator()
    {
        RuleFor(command => command.UserId).NotEmpty();
    }
}
