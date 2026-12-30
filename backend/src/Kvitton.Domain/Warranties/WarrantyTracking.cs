using Kvitton.Domain.Common;
using Kvitton.Domain.Receipts;

namespace Kvitton.Domain.Warranties;

public sealed class WarrantyTracking : AggregateRoot<WarrantyTrackingId>
{
    public const int MaxProductNameLength = 300;

    public const int MaxNoteLength = 1000;

    public const int MaxWarrantyMonths = 600;

    public const int ReminderLeadDays = 30;

    private WarrantyTracking()
    {
    }

    private WarrantyTracking(
        WarrantyTrackingId id,
        Guid userId,
        ReceiptId receiptId,
        Guid? receiptItemId,
        string productName,
        int warrantyMonths,
        DateOnly purchaseDate,
        string? note)
        : base(id)
    {
        UserId = userId;
        ReceiptId = receiptId;
        ReceiptItemId = receiptItemId;
        ProductName = productName;
        WarrantyMonths = warrantyMonths;
        PurchaseDate = purchaseDate;
        ExpiresOn = purchaseDate.AddMonths(warrantyMonths);
        Note = note;
    }

    public Guid UserId { get; private set; }

    public ReceiptId ReceiptId { get; private set; }

    public Guid? ReceiptItemId { get; private set; }

    public string ProductName { get; private set; } = string.Empty;

    public int WarrantyMonths { get; private set; }

    public DateOnly PurchaseDate { get; private set; }

    public DateOnly ExpiresOn { get; private set; }

    public DateTimeOffset? ReminderSentAtUtc { get; private set; }

    public string? Note { get; private set; }

    public static WarrantyTracking Create(
        WarrantyTrackingId id,
        Guid userId,
        ReceiptId receiptId,
        Guid? receiptItemId,
        string productName,
        int warrantyMonths,
        DateOnly purchaseDate,
        string? note)
    {
        ArgumentNullException.ThrowIfNull(productName);

        return new WarrantyTracking(
            id,
            RequireUser(userId),
            receiptId,
            RequireItem(receiptItemId),
            RequireProductName(productName),
            RequireWarrantyMonths(warrantyMonths),
            RequirePurchaseDate(purchaseDate),
            NormaliseNote(note));
    }

    public void Revise(string productName, int warrantyMonths, string? note)
    {
        ArgumentNullException.ThrowIfNull(productName);

        ProductName = RequireProductName(productName);
        WarrantyMonths = RequireWarrantyMonths(warrantyMonths);
        Note = NormaliseNote(note);
        ExpiresOn = PurchaseDate.AddMonths(WarrantyMonths);
    }

    public void MarkReminderSent(DateTimeOffset sentAtUtc)
    {
        if (sentAtUtc == default)
        {
            throw new ArgumentException(
                "A reminder is sent at a real instant, never the default DateTimeOffset.",
                nameof(sentAtUtc));
        }

        ReminderSentAtUtc = sentAtUtc;
    }

    public bool HasExpiredAsOf(DateOnly asOf) => asOf > ExpiresOn;

    public int DaysUntilExpiry(DateOnly asOf) => ExpiresOn.DayNumber - asOf.DayNumber;

    private static Guid RequireUser(Guid userId)
    {
        if (userId == Guid.Empty)
        {
            throw new ArgumentException("A warranty must belong to a real user.", nameof(userId));
        }

        return userId;
    }

    private static Guid? RequireItem(Guid? receiptItemId)
    {
        if (receiptItemId == Guid.Empty)
        {
            throw new ArgumentException(
                "A warranty's line reference is a real receipt-item id or nothing, never the empty Guid.",
                nameof(receiptItemId));
        }

        return receiptItemId;
    }

    private static string RequireProductName(string productName)
    {
        var trimmed = productName.Trim();

        if (trimmed.Length == 0)
        {
            throw new ArgumentException(
                "A warranty needs the name of what it covers (spec §15.6).",
                nameof(productName));
        }

        if (trimmed.Length > MaxProductNameLength)
        {
            throw new ArgumentException(
                $"A product name fits {MaxProductNameLength} characters (spec §7.8).",
                nameof(productName));
        }

        return trimmed;
    }

    private static int RequireWarrantyMonths(int warrantyMonths)
    {
        if (warrantyMonths is < 1 or > MaxWarrantyMonths)
        {
            throw new ArgumentOutOfRangeException(
                nameof(warrantyMonths),
                warrantyMonths,
                $"A warranty runs from 1 to {MaxWarrantyMonths} months.");
        }

        return warrantyMonths;
    }

    private static DateOnly RequirePurchaseDate(DateOnly purchaseDate)
    {
        if (purchaseDate == default)
        {
            throw new ArgumentException(
                "A warranty needs a real purchase date to run from (spec §7.8).",
                nameof(purchaseDate));
        }

        return purchaseDate;
    }

    private static string? NormaliseNote(string? note)
    {
        if (note is null)
        {
            return null;
        }

        var trimmed = note.Trim();

        if (trimmed.Length == 0)
        {
            return null;
        }

        if (trimmed.Length > MaxNoteLength)
        {
            throw new ArgumentException(
                $"A note fits {MaxNoteLength} characters (spec §7.8).",
                nameof(note));
        }

        return trimmed;
    }
}
