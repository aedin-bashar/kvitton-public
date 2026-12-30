using Kvitton.Application.Receipts;
using Kvitton.Infrastructure.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace Kvitton.Infrastructure.Persistence;

public sealed class SqlReceiptProcessingAttemptStore : IReceiptProcessingAttemptStore
{
    private readonly KvittonDbContext _context;

    public SqlReceiptProcessingAttemptStore(KvittonDbContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        _context = context;
    }

    public void Add(NewProcessingAttempt attempt)
    {
        ArgumentNullException.ThrowIfNull(attempt);

        _context.Set<ReceiptProcessingAttempt>().Add(new ReceiptProcessingAttempt
        {
            ReceiptId = attempt.ReceiptId,
            AttemptNumber = attempt.AttemptNumber,
            StartedAtUtc = attempt.StartedAtUtc,
            FinishedAtUtc = attempt.FinishedAtUtc,
            Outcome = attempt.Outcome,
            ProviderOperationId = attempt.ProviderOperationId,
            ErrorCode = attempt.ErrorCode,
            ErrorDetail = attempt.ErrorDetail,
            QuotaReservationId = attempt.QuotaReservationId,
            DurationMs = attempt.DurationMs,
        });
    }
}
