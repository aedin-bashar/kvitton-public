using FluentValidation;

namespace Kvitton.Application.Search;

internal sealed class SearchReceiptsValidator : AbstractValidator<SearchReceipts>
{
    public SearchReceiptsValidator()
    {
        RuleFor(query => query.UserId).NotEmpty();

        RuleFor(query => query.Query)
            .NotNull()
            .Must(value => value is not null
                && value.Trim().Length is >= SearchReceipts.MinQueryLength
                    and <= SearchReceipts.MaxQueryLength)
            .WithMessage(
                "q must be between "
                + $"{SearchReceipts.MinQueryLength} and {SearchReceipts.MaxQueryLength} "
                + "characters once surrounding spaces are removed.");
    }
}
