using FluentValidation;

namespace Kvitton.Application.Profile;

internal sealed class GetProfileValidator : AbstractValidator<GetProfile>
{
    public GetProfileValidator()
    {
        RuleFor(query => query.UserId).NotEmpty();
    }
}
