using Kvitton.Application.Privacy;
using Kvitton.Infrastructure.Identity;
using Kvitton.Infrastructure.Persistence;
using Kvitton.Infrastructure.Persistence.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Kvitton.Infrastructure.Privacy;

public sealed class AccountEraser : IAccountEraser
{
    private readonly KvittonDbContext _context;
    private readonly UserManager<ApplicationUser> _users;

    public AccountEraser(KvittonDbContext context, UserManager<ApplicationUser> users)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(users);

        _context = context;
        _users = users;
    }

    public async Task<AccountErasureOutcome?> EraseAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        var user = await _users.FindByIdAsync(userId.ToString()).ConfigureAwait(false);

        if (user is null)
        {
            return null;
        }

        var email = user.Email ?? user.UserName ?? string.Empty;

        await using var transaction = await _context.Database
            .BeginTransactionAsync(cancellationToken)
            .ConfigureAwait(false);

        var ownReceipts = _context.Receipts
            .IgnoreQueryFilters()
            .Where(receipt => receipt.UserId == userId);

        var receiptsErased = await ownReceipts
            .CountAsync(cancellationToken)
            .ConfigureAwait(false);

        var imagesErased = await _context.Set<ReceiptImage>()
            .Join(
                ownReceipts,
                image => image.ReceiptId,
                receipt => receipt.Id,
                (image, _) => image.Id)
            .CountAsync(cancellationToken)
            .ConfigureAwait(false);

        await _context.Set<ReceiptDuplicateFlag>()
            .Where(flag =>
                ownReceipts.Any(receipt => receipt.Id == flag.ReceiptId) ||
                ownReceipts.Any(receipt => receipt.Id == flag.MatchedReceiptId))
            .ExecuteDeleteAsync(cancellationToken)
            .ConfigureAwait(false);

        await _context.AnalysisQuotaReservations
            .Where(reservation => reservation.UserId == userId)
            .ExecuteDeleteAsync(cancellationToken)
            .ConfigureAwait(false);

        var result = await _users.DeleteAsync(user).ConfigureAwait(false);

        if (!result.Succeeded)
        {
            throw new InvalidOperationException(
                $"Erasing account {userId} failed: "
                + string.Join("; ", result.Errors.Select(error => error.Description)));
        }

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);

        return new AccountErasureOutcome(email, receiptsErased, imagesErased);
    }
}
