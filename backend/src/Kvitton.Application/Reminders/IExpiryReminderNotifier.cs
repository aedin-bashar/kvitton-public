namespace Kvitton.Application.Reminders;

public interface IExpiryReminderNotifier
{
    public Task<bool> NotifyAsync(ExpiryReminderDigest digest, CancellationToken cancellationToken = default);
}

public sealed record ExpiryReminderDigest(
    Guid UserId,
    DateOnly Today,
    IReadOnlyList<DueWarranty> Warranties,
    IReadOnlyList<ClosingReturnWindow> ReturnWindows);
