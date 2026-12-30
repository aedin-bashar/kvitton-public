using Kvitton.Application.Reminders;
using Kvitton.Domain.Receipts;
using Microsoft.EntityFrameworkCore;

namespace Kvitton.Infrastructure.Persistence;

public sealed class SqlExpiryReminderReadModel : IExpiryReminderReadModel
{
    private const string MerchantNameRawProperty =
        Configurations.ReceiptConfiguration.MerchantNameRawProperty;

    private readonly KvittonDbContext _context;

    public SqlExpiryReminderReadModel(KvittonDbContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        _context = context;
    }

    public async Task<ExpiryReminderCandidates> ReadDueAsync(
        DateOnly today,
        int warrantyLeadDays,
        int returnLeadDays,
        CancellationToken cancellationToken = default)
    {
        var warrantyCutoff = today.AddDays(warrantyLeadDays);
        var returnCutoff = today.AddDays(returnLeadDays);

        var warranties = await _context.WarrantyTrackings
            .AsNoTracking()
            .Where(warranty =>
                warranty.ReminderSentAtUtc == null
                && warranty.ExpiresOn >= today
                && warranty.ExpiresOn <= warrantyCutoff)
            .OrderBy(warranty => warranty.ExpiresOn)
            .ThenBy(warranty => warranty.Id)
            .Select(warranty => new DueWarranty(
                warranty.Id,
                warranty.UserId,
                warranty.ProductName,
                warranty.ExpiresOn))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var returnWindows = await _context.Receipts
            .AsNoTracking()
            .Where(receipt =>
                (receipt.Status == ReceiptStatus.NeedsReview || receipt.Status == ReceiptStatus.Confirmed)
                && receipt.ReturnWindowDays > 0
                && receipt.ReturnDeadlineDate != null
                && receipt.ReturnDeadlineDate >= today
                && receipt.ReturnDeadlineDate <= returnCutoff)
            .OrderBy(receipt => receipt.ReturnDeadlineDate)
            .ThenBy(receipt => receipt.Id)
            .Select(receipt => new ClosingReturnWindow(
                receipt.Id,
                receipt.UserId,
                EF.Property<string?>(receipt, MerchantNameRawProperty),
                receipt.ReturnDeadlineDate!.Value))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return new ExpiryReminderCandidates(warranties, returnWindows);
    }
}
