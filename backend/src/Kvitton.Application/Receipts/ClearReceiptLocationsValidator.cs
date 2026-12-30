using FluentValidation;

namespace Kvitton.Application.Receipts;

internal sealed class ClearReceiptLocationsValidator : AbstractValidator<ClearReceiptLocations>
{
    public ClearReceiptLocationsValidator()
    {
        RuleFor(command => command.UserId).NotEmpty();
    }
}
