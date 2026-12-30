using FluentValidation;

namespace Kvitton.Application.Export;

internal sealed class ExportReceiptsPdfValidator : AbstractValidator<ExportReceiptsPdf>
{
    public ExportReceiptsPdfValidator()
    {
        RuleFor(request => request.UserId).NotEmpty();

        RuleFor(request => request)
            .Must(request => request.From is null == request.To is null)
            .WithName(nameof(ExportReceiptsPdf.From))
            .WithMessage("Give both from and to, or neither.");

        RuleFor(request => request)
            .Must(request => request.From is not { } from || request.To is not { } to || from <= to)
            .WithName(nameof(ExportReceiptsPdf.To))
            .WithMessage("The period may not end before it starts.");

        RuleFor(request => request)
            .Must(request => request.From is not { } from || from > DateOnly.MinValue)
            .WithName(nameof(ExportReceiptsPdf.From))
            .WithMessage("A period cannot start on the first day the calendar has.");
    }
}
