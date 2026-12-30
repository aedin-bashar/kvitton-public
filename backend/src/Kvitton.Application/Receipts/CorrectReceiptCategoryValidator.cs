using FluentValidation;

namespace Kvitton.Application.Receipts;

internal sealed class CorrectReceiptCategoryValidator : AbstractValidator<CorrectReceiptCategory>
{
    public CorrectReceiptCategoryValidator()
    {
        RuleFor(command => command.UserId).NotEmpty();
    }
}
