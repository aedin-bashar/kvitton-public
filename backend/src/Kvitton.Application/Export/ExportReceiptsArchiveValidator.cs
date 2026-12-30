using FluentValidation;

namespace Kvitton.Application.Export;

internal sealed class ExportReceiptsArchiveValidator : AbstractValidator<ExportReceiptsArchive>
{
    public ExportReceiptsArchiveValidator()
    {
        RuleFor(request => request.UserId).NotEmpty();
    }
}
