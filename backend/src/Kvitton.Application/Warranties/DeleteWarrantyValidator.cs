using FluentValidation;

namespace Kvitton.Application.Warranties;

internal sealed class DeleteWarrantyValidator : AbstractValidator<DeleteWarranty>
{
    public DeleteWarrantyValidator()
    {
        RuleFor(command => command.UserId).NotEmpty();
    }
}
