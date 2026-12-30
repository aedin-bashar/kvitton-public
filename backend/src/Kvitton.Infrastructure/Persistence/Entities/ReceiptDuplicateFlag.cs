using Kvitton.Application.Receipts;
using Kvitton.Domain.Receipts;

namespace Kvitton.Infrastructure.Persistence.Entities;

public class ReceiptDuplicateFlag
{
    public Guid Id { get; set; }

    public ReceiptId ReceiptId { get; set; }

    public ReceiptId MatchedReceiptId { get; set; }

    public DuplicateMatchKind MatchKind { get; set; }

    public decimal Score { get; set; }

    public DateTimeOffset DetectedAtUtc { get; set; }

    public DuplicateResolution Resolution { get; set; }

    public DateTimeOffset? ResolvedAtUtc { get; set; }
}
