using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Domain.Receipts;
using Kvitton.Domain.Warranties;

namespace Kvitton.Application.Reminders;

public sealed record SendExpiryReminders(DateOnly Today) : IRequest<Result<ExpiryRemindersSent>>;

public sealed record ExpiryRemindersSent(
    int UsersNotified,
    int WarrantiesIncluded,
    int ReturnWindowsIncluded);
