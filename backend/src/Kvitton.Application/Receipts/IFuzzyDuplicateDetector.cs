using Kvitton.Domain.Receipts;

namespace Kvitton.Application.Receipts;

public sealed record FuzzyDuplicate(ReceiptId MatchedReceiptId, decimal Score);

public interface IFuzzyDuplicateDetector
{
    public Task<IReadOnlyList<FuzzyDuplicate>> DetectAsync(
        Receipt receipt,
        DateTimeOffset nowUtc,
        CancellationToken cancellationToken = default);
}
