using Kvitton.Domain.Receipts;

namespace Kvitton.Application.Receipts;

internal sealed class FuzzyDuplicateDetector : IFuzzyDuplicateDetector
{
    private readonly IReceiptRepository _receipts;
    private readonly IReceiptDuplicateFlagStore _flags;

    public FuzzyDuplicateDetector(IReceiptRepository receipts, IReceiptDuplicateFlagStore flags)
    {
        ArgumentNullException.ThrowIfNull(receipts);
        ArgumentNullException.ThrowIfNull(flags);

        _receipts = receipts;
        _flags = flags;
    }

    public async Task<IReadOnlyList<FuzzyDuplicate>> DetectAsync(
        Receipt receipt,
        DateTimeOffset nowUtc,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(receipt);

        if (FuzzyDuplicateCriteria.For(receipt) is not { } criteria)
        {
            return [];
        }

        var candidates = await _receipts
            .FindFuzzyDuplicatesAsync(criteria, cancellationToken)
            .ConfigureAwait(false);

        if (candidates.Count == 0)
        {
            return [];
        }

        var alreadyFlagged = await _flags
            .ListMatchedAsync(receipt.Id, cancellationToken)
            .ConfigureAwait(false);

        var flagged = new List<FuzzyDuplicate>(candidates.Count);

        foreach (var candidate in candidates)
        {
            if (alreadyFlagged.Contains(candidate.Id))
            {
                continue;
            }

            var score = criteria.ScoreOf(candidate);

            _flags.Add(new NewDuplicateFlag(
                receipt.Id,
                candidate.Id,
                DuplicateMatchKind.Fuzzy,
                score,
                nowUtc,
                DuplicateResolution.Pending,
                ResolvedAtUtc: null));

            flagged.Add(new FuzzyDuplicate(candidate.Id, score));
        }

        return flagged;
    }
}
