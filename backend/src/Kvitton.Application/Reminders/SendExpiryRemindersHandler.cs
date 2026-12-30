using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Warranties;
using Kvitton.Domain.Receipts;
using Kvitton.Domain.Warranties;

namespace Kvitton.Application.Reminders;

internal sealed class SendExpiryRemindersHandler
    : IRequestHandler<SendExpiryReminders, Result<ExpiryRemindersSent>>
{
    private readonly IExpiryReminderReadModel _readModel;
    private readonly IExpiryReminderNotifier _notifier;
    private readonly IWarrantyRepository _warranties;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IClock _clock;

    public SendExpiryRemindersHandler(
        IExpiryReminderReadModel readModel,
        IExpiryReminderNotifier notifier,
        IWarrantyRepository warranties,
        IUnitOfWork unitOfWork,
        IClock clock)
    {
        ArgumentNullException.ThrowIfNull(readModel);
        ArgumentNullException.ThrowIfNull(notifier);
        ArgumentNullException.ThrowIfNull(warranties);
        ArgumentNullException.ThrowIfNull(unitOfWork);
        ArgumentNullException.ThrowIfNull(clock);

        _readModel = readModel;
        _notifier = notifier;
        _warranties = warranties;
        _unitOfWork = unitOfWork;
        _clock = clock;
    }

    public async Task<Result<ExpiryRemindersSent>> HandleAsync(
        SendExpiryReminders request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var candidates = await _readModel
            .ReadDueAsync(
                request.Today,
                WarrantyTracking.ReminderLeadDays,
                Receipt.ReturnReminderLeadDays,
                cancellationToken)
            .ConfigureAwait(false);

        if (candidates.Warranties.Count is 0 && candidates.ReturnWindows.Count is 0)
        {
            return new ExpiryRemindersSent(0, 0, 0);
        }

        var sentAt = _clock.UtcNow;

        var recipients = candidates.Warranties
            .Select(warranty => warranty.UserId)
            .Concat(candidates.ReturnWindows.Select(window => window.UserId))
            .Distinct();

        var usersNotified = 0;
        var warrantiesIncluded = 0;
        var returnWindowsIncluded = 0;
        var anyStamped = false;

        foreach (var userId in recipients)
        {
            var userWarranties = candidates.Warranties
                .Where(warranty => warranty.UserId == userId)
                .ToList();

            var userWindows = candidates.ReturnWindows
                .Where(window => window.UserId == userId)
                .ToList();

            var sent = await _notifier
                .NotifyAsync(
                    new ExpiryReminderDigest(userId, request.Today, userWarranties, userWindows),
                    cancellationToken)
                .ConfigureAwait(false);

            if (!sent)
            {
                continue;
            }

            usersNotified++;
            warrantiesIncluded += userWarranties.Count;
            returnWindowsIncluded += userWindows.Count;

            if (userWarranties.Count is 0)
            {
                continue;
            }

            var tracked = await _warranties
                .ListPendingReminderAsync(
                    userId,
                    request.Today,
                    WarrantyTracking.ReminderLeadDays,
                    cancellationToken)
                .ConfigureAwait(false);

            foreach (var warranty in tracked)
            {
                warranty.MarkReminderSent(sentAt);
                anyStamped = true;
            }
        }

        if (anyStamped)
        {
            await _unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }

        return new ExpiryRemindersSent(usersNotified, warrantiesIncluded, returnWindowsIncluded);
    }
}
