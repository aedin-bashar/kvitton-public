using FluentValidation;

namespace Kvitton.Application.Receipts;

internal sealed class GetReceiptValidator : AbstractValidator<GetReceipt>
{
    public GetReceiptValidator()
    {
        RuleFor(query => query.UserId).NotEmpty();
    }
}
