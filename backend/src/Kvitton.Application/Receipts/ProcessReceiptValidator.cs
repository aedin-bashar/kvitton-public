using FluentValidation;

namespace Kvitton.Application.Receipts;

internal sealed class ProcessReceiptValidator : AbstractValidator<ProcessReceipt>
{
    public ProcessReceiptValidator() => RuleFor(command => command.UserId).NotEmpty();
}
