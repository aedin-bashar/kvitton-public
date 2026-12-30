using FluentValidation;

namespace Kvitton.Application.Export;

internal sealed class ExportReceiptsCsvValidator : AbstractValidator<ExportReceiptsCsv>
{
    public ExportReceiptsCsvValidator()
    {
        RuleFor(request => request.UserId).NotEmpty();
    }
}
