using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Quotas;
using Kvitton.Domain.Receipts;

namespace Kvitton.Application.Receipts;

public sealed record UploadReceipt(
    Guid UserId,
    byte[] Content,
    string? OriginalFileName,
    bool AllowDuplicate = false,
    decimal? Latitude = null,
    decimal? Longitude = null)
    : IRequest<Result<UploadReceiptOutcome>>, IRequiresCurrentQuotaPeriod;

public sealed record UploadReceiptOutcome
{
    private UploadReceiptOutcome(UploadedReceipt? stored, ExactDuplicateMatch? duplicate)
    {
        Stored = stored;
        Duplicate = duplicate;
    }

    public UploadedReceipt? Stored { get; }

    public ExactDuplicateMatch? Duplicate { get; }

    public static UploadReceiptOutcome Accepted(UploadedReceipt receipt)
    {
        ArgumentNullException.ThrowIfNull(receipt);

        return new UploadReceiptOutcome(receipt, null);
    }

    public static UploadReceiptOutcome AlreadyStored(ExactDuplicateMatch match)
    {
        ArgumentNullException.ThrowIfNull(match);

        return new UploadReceiptOutcome(null, match);
    }
}

public sealed record UploadedReceipt(ReceiptId Id, ReceiptStatus Status);
