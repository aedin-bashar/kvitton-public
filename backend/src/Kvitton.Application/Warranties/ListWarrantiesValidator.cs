using FluentValidation;

namespace Kvitton.Application.Warranties;

internal sealed class ListWarrantiesValidator : AbstractValidator<ListWarranties>
{
    public ListWarrantiesValidator()
    {
        RuleFor(query => query.UserId).NotEmpty();
    }
}
