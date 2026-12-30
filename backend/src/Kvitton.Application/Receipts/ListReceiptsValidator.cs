using FluentValidation;
using Kvitton.Application.Search;

namespace Kvitton.Application.Receipts;

internal sealed class ListReceiptsValidator : AbstractValidator<ListReceipts>
{
    public ListReceiptsValidator()
    {
        RuleFor(query => query.UserId).NotEmpty();

        RuleFor(query => query.Page).GreaterThanOrEqualTo(1);

        RuleFor(query => query.PageSize)
            .InclusiveBetween(1, ListReceipts.MaxPageSize);

        RuleFor(query => query.From)
            .Must((query, from) => (from is null && query.To is null) || from <= query.To)
            .WithMessage("Supply both purchase dates in chronological order.");

        RuleFor(query => query.Search)
            .Must(value => value is null
                || value.Trim().Length is >= SearchReceipts.MinQueryLength
                    and <= SearchReceipts.MaxQueryLength)
            .WithMessage(
                "q must be between "
                + $"{SearchReceipts.MinQueryLength} and {SearchReceipts.MaxQueryLength} "
                + "characters once surrounding spaces are removed.");
    }
}
