using FluentValidation;

namespace Kvitton.Application.Returns;

internal sealed class ListOpenReturnsValidator : AbstractValidator<ListOpenReturns>
{
    public ListOpenReturnsValidator()
    {
        RuleFor(query => query.UserId).NotEmpty();
    }
}
