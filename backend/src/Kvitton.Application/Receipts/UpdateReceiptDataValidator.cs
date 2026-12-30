using FluentValidation;

namespace Kvitton.Application.Receipts;

internal sealed class UpdateReceiptDataValidator : AbstractValidator<UpdateReceiptData>
{
    public UpdateReceiptDataValidator()
    {
        RuleFor(command => command.UserId).NotEmpty();

        RuleFor(command => command.Corrections).NotNull();

        When(command => command.Corrections is not null, () =>
        {
            RuleFor(command => command.Corrections.Items).NotNull();

            When(command => command.Corrections.Items is not null, () =>
            {
                RuleFor(command => command.Corrections.Items.Count)
                    .LessThanOrEqualTo(UpdateReceiptData.MaxItems);

                RuleForEach(command => command.Corrections.Items).NotNull();
            });

            RuleFor(command => command.Corrections.CurrencyCode)
                .NotEmpty()
                .When(command => HasAnAmount(command.Corrections));
        });
    }

    private static bool HasAnAmount(Domain.Receipts.ReceiptCorrections corrections) =>
        corrections.Subtotal is not null
        || corrections.TotalTax is not null
        || corrections.Tip is not null
        || corrections.Total is not null;
}
