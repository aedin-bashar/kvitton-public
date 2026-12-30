using FluentValidation;

namespace Kvitton.Application.Receipts;

internal sealed class UploadReceiptValidator : AbstractValidator<UploadReceipt>
{
    public UploadReceiptValidator()
    {
        RuleFor(command => command.UserId).NotEmpty();

        RuleFor(command => command.Content).NotNull();

        RuleFor(command => command.Latitude)
            .InclusiveBetween(-90m, 90m)
            .When(command => command.Latitude is not null);

        RuleFor(command => command.Longitude)
            .InclusiveBetween(-180m, 180m)
            .When(command => command.Longitude is not null);

        RuleFor(command => command)
            .Must(command => (command.Latitude is null) == (command.Longitude is null));
    }
}
