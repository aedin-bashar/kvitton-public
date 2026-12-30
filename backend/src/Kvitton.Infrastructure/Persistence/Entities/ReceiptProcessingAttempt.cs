using Kvitton.Application.Receipts;
using Kvitton.Domain.Receipts;

namespace Kvitton.Infrastructure.Persistence.Entities;

public class ReceiptProcessingAttempt
{
    public Guid Id { get; set; }

    public ReceiptId ReceiptId { get; set; }

    public int AttemptNumber { get; set; }

    public DateTimeOffset StartedAtUtc { get; set; }

    public DateTimeOffset? FinishedAtUtc { get; set; }

    public ProcessingAttemptOutcome Outcome { get; set; }

    public string? ProviderOperationId { get; set; }

    public string? ErrorCode { get; set; }

    public string? ErrorDetail { get; set; }

    public Guid? QuotaReservationId { get; set; }

    public int? DurationMs { get; set; }
}
