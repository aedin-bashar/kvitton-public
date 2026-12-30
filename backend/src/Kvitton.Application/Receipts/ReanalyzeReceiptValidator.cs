using FluentValidation;

namespace Kvitton.Application.Receipts;

internal sealed class ReanalyzeReceiptValidator : AbstractValidator<ReanalyzeReceipt>
{
    public ReanalyzeReceiptValidator() => RuleFor(command => command.UserId).NotEmpty();
}
