using FluentValidation;

namespace Kvitton.Application.Privacy;

internal sealed class ExportMyDataValidator : AbstractValidator<ExportMyData>
{
    public ExportMyDataValidator()
    {
        RuleFor(request => request.UserId).NotEmpty();
    }
}
