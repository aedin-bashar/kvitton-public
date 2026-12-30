using Kvitton.Application.Common;
using Kvitton.Application.Warranties;
using Kvitton.Domain.Receipts;
using Kvitton.Domain.Warranties;

namespace Kvitton.Application.Tests.Warranties;

internal sealed class FakeWarrantyRepository : IWarrantyRepository
{
    public List<WarrantyTracking> Warranties { get; } = [];

    public List<WarrantyTracking> Added { get; } = [];

    public List<WarrantyTracking> Removed { get; } = [];

    public void Add(WarrantyTracking warranty)
    {
        Warranties.Add(warranty);
        Added.Add(warranty);
    }

    public Task<WarrantyTracking?> FindOwnedAsync(
        WarrantyTrackingId id,
        Guid userId,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(Warranties.Find(w => w.Id == id && w.UserId == userId));

    public Task<IReadOnlyList<WarrantyTracking>> ListForAsync(
        Guid userId,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<WarrantyTracking>>(
        [
            .. Warranties
                .Where(w => w.UserId == userId)
                .OrderBy(w => w.ExpiresOn)
                .ThenBy(w => w.Id.Value),
        ]);

    public Task<IReadOnlyList<WarrantyTracking>> ListPendingReminderAsync(
        Guid userId,
        DateOnly asOf,
        int leadDays,
        CancellationToken cancellationToken = default)
    {
        var cutoff = asOf.AddDays(leadDays);

        return Task.FromResult<IReadOnlyList<WarrantyTracking>>(
        [
            .. Warranties
                .Where(w => w.UserId == userId
                    && w.ReminderSentAtUtc is null
                    && w.ExpiresOn >= asOf
                    && w.ExpiresOn <= cutoff)
                .OrderBy(w => w.ExpiresOn)
                .ThenBy(w => w.Id.Value),
        ]);
    }

    public void Remove(WarrantyTracking warranty)
    {
        Warranties.Remove(warranty);
        Removed.Add(warranty);
    }
}

internal sealed class FakeUnitOfWork : IUnitOfWork
{
    public int Saves { get; private set; }

    public Task SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        Saves++;

        return Task.CompletedTask;
    }
}

internal sealed class FakeClock : IClock
{
    public FakeClock(DateTimeOffset now) => UtcNow = now;

    public DateTimeOffset UtcNow { get; set; }
}

internal static class WarrantyReceipts
{
    private static readonly DateTimeOffset Uploaded = new(2026, 1, 20, 9, 0, 0, TimeSpan.Zero);

    public static Receipt Reviewed(
        Guid userId,
        ReceiptStatus status = ReceiptStatus.Confirmed,
        DateOnly? transactionDate = null)
    {
        var receipt = Receipt.Upload(ReceiptId.New(), userId, Uploaded);
        receipt.Queue(Uploaded.AddSeconds(1));
        receipt.BeginProcessing(Uploaded.AddSeconds(11));

        receipt.RecordExtraction(
            new ReceiptReading
            {
                Merchant = ExtractedField<MerchantName>.Extracted(MerchantName.From("ELGIGANTEN"), 0.98m),
                TransactionDate = transactionDate is { } date
                    ? ExtractedField<DateOnly>.Extracted(date, 0.95m)
                    : null,
                Items = [new(ReceiptItemValues.From("Kaffebryggare", totalPrice: 899m), 0.9m)],
            },
            Uploaded.AddSeconds(12));

        receipt.CompleteExtraction(Uploaded.AddSeconds(14));

        if (status is ReceiptStatus.Confirmed)
        {
            receipt.Confirm(Uploaded.AddMinutes(3));
        }

        return receipt;
    }

    public static Receipt StillProcessing(Guid userId)
    {
        var receipt = Receipt.Upload(ReceiptId.New(), userId, Uploaded);
        receipt.Queue(Uploaded.AddSeconds(1));
        receipt.BeginProcessing(Uploaded.AddSeconds(11));

        return receipt;
    }
}
