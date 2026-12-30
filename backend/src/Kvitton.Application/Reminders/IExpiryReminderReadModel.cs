using Kvitton.Domain.Receipts;
using Kvitton.Domain.Warranties;

namespace Kvitton.Application.Reminders;

public interface IExpiryReminderReadModel
{
    public Task<ExpiryReminderCandidates> ReadDueAsync(
        DateOnly today,
        int warrantyLeadDays,
        int returnLeadDays,
        CancellationToken cancellationToken = default);
}

public sealed record ExpiryReminderCandidates(
    IReadOnlyList<DueWarranty> Warranties,
    IReadOnlyList<ClosingReturnWindow> ReturnWindows);

public sealed record DueWarranty(
    WarrantyTrackingId Id,
    Guid UserId,
    string ProductName,
    DateOnly ExpiresOn);

public sealed record ClosingReturnWindow(
    ReceiptId ReceiptId,
    Guid UserId,
    string? MerchantName,
    DateOnly ReturnDeadline);
