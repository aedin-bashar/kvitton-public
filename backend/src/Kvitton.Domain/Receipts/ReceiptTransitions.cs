namespace Kvitton.Domain.Receipts;

public readonly record struct ReceiptTransition(ReceiptStatus From, ReceiptStatus To)
{
    public override string ToString() => $"{From} → {To}";
}

public static class ReceiptTransitions
{
    private static readonly ReceiptTransition[] AllowedTransitions =
    [
        new(ReceiptStatus.Uploaded, ReceiptStatus.Queued),

        new(ReceiptStatus.Queued, ReceiptStatus.Processing),

        new(ReceiptStatus.Queued, ReceiptStatus.WaitingForQuota),

        new(ReceiptStatus.Processing, ReceiptStatus.NeedsReview),
        new(ReceiptStatus.Processing, ReceiptStatus.Confirmed),

        new(ReceiptStatus.Processing, ReceiptStatus.WaitingForQuota),

        new(ReceiptStatus.Processing, ReceiptStatus.Failed),

        new(ReceiptStatus.Processing, ReceiptStatus.Queued),

        new(ReceiptStatus.WaitingForQuota, ReceiptStatus.Queued),

        new(ReceiptStatus.NeedsReview, ReceiptStatus.Queued),

        new(ReceiptStatus.NeedsReview, ReceiptStatus.Confirmed),

        new(ReceiptStatus.Confirmed, ReceiptStatus.NeedsReview),
        new(ReceiptStatus.Confirmed, ReceiptStatus.Queued),

        new(ReceiptStatus.Failed, ReceiptStatus.Queued),
    ];

    private static readonly HashSet<ReceiptTransition> Lookup = [.. AllowedTransitions];

    public static IReadOnlyList<ReceiptTransition> All => AllowedTransitions;

    public static bool IsAllowed(ReceiptStatus from, ReceiptStatus to) =>
        Lookup.Contains(new ReceiptTransition(from, to));
}
