using Kvitton.Application.Search;

namespace Kvitton.Application.Receipts;

/// <summary>
/// The receipt list's free-text filter: a merchant name or item description containing
/// <see cref="Term"/>, or a total inside the same amount window global search uses.
/// </summary>
public sealed record ReceiptTextSearch(string Term, decimal? MinTotal, decimal? MaxTotal)
{
    public static ReceiptTextSearch? From(string? query)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return null;
        }

        var term = query.Trim();
        var window = SearchReceiptsHandler.AmountWindow(term);

        return new ReceiptTextSearch(term, window?.Min, window?.Max);
    }
}
