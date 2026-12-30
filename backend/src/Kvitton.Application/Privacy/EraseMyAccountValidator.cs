using FluentValidation;

namespace Kvitton.Application.Privacy;

internal sealed class EraseMyAccountValidator : AbstractValidator<EraseMyAccount>
{
    public EraseMyAccountValidator()
    {
        RuleFor(request => request.UserId).NotEmpty();
    }
}
