using FluentValidation;
using Kvitton.Domain.Warranties;

namespace Kvitton.Application.Warranties;

internal sealed class CreateWarrantyValidator : AbstractValidator<CreateWarranty>
{
    public CreateWarrantyValidator()
    {
        RuleFor(command => command.UserId).NotEmpty();

        RuleFor(command => command.ProductName)
            .NotEmpty()
            .Must(name => name is null || name.Trim().Length <= WarrantyTracking.MaxProductNameLength)
            .WithMessage($"'{{PropertyName}}' fits {WarrantyTracking.MaxProductNameLength} characters.");

        RuleFor(command => command.WarrantyMonths)
            .InclusiveBetween(1, WarrantyTracking.MaxWarrantyMonths);

        RuleFor(command => command.Note)
            .Must(note => note is null || note.Trim().Length <= WarrantyTracking.MaxNoteLength)
            .WithMessage($"'{{PropertyName}}' fits {WarrantyTracking.MaxNoteLength} characters.");
    }
}
