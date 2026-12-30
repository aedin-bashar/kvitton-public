using FluentValidation;

namespace Kvitton.Application.Export;

internal sealed class ExportReceiptsXlsxValidator : AbstractValidator<ExportReceiptsXlsx>
{
    public ExportReceiptsXlsxValidator()
    {
        RuleFor(request => request.UserId).NotEmpty();
    }
}
