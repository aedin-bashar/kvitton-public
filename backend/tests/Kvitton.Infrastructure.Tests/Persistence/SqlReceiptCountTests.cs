using Kvitton.Application.Receipts;
using Kvitton.Domain.Receipts;
using Kvitton.Infrastructure.Identity;
using Kvitton.Infrastructure.Persistence;
using Kvitton.Infrastructure.Tests.Database;
using Microsoft.EntityFrameworkCore;

namespace Kvitton.Infrastructure.Tests.Persistence;

[Collection(SqlServerCollection.Name)]
public class SqlReceiptCountTests
{
    private static readonly DateTimeOffset Now = new(2026, 8, 7, 9, 30, 0, TimeSpan.Zero);

    private readonly SqlServerDatabase _database;

    public SqlReceiptCountTests(SqlServerDatabase database)
    {
        _database = database;
    }

    [RequiresSqlServerFact]
    public async Task It_counts_one_users_receipts_in_one_status()
    {
        var mine = await SeedUserAsync().ConfigureAwait(true);
        var theirs = await SeedUserAsync().ConfigureAwait(true);

        await SeedAsync(mine, ReceiptStatus.WaitingForQuota).ConfigureAwait(true);
        await SeedAsync(mine, ReceiptStatus.WaitingForQuota).ConfigureAwait(true);
        await SeedAsync(mine, ReceiptStatus.Queued).ConfigureAwait(true);
        await SeedAsync(mine, ReceiptStatus.NeedsReview).ConfigureAwait(true);
        await SeedAsync(theirs, ReceiptStatus.WaitingForQuota).ConfigureAwait(true);

        Assert.Equal(2, await CountAsync(mine, ReceiptStatus.WaitingForQuota).ConfigureAwait(true));
        Assert.Equal(1, await CountAsync(mine, ReceiptStatus.Queued).ConfigureAwait(true));
        Assert.Equal(1, await CountAsync(theirs, ReceiptStatus.WaitingForQuota).ConfigureAwait(true));
    }

    [RequiresSqlServerFact]
    public async Task A_user_with_nothing_in_that_status_counts_none()
    {
        var user = await SeedUserAsync().ConfigureAwait(true);

        await SeedAsync(user, ReceiptStatus.Queued).ConfigureAwait(true);

        Assert.Equal(0, await CountAsync(user, ReceiptStatus.WaitingForQuota).ConfigureAwait(true));
    }

    [RequiresSqlServerFact]
    public async Task A_deleted_receipt_is_not_counted()
    {
        var user = await SeedUserAsync().ConfigureAwait(true);

        var waiting = await SeedAsync(user, ReceiptStatus.WaitingForQuota).ConfigureAwait(true);

        Assert.Equal(1, await CountAsync(user, ReceiptStatus.WaitingForQuota).ConfigureAwait(true));

        await using (var context = _database.CreateContext())
        {
            var receipt = await context.Receipts
                .SingleAsync(candidate => candidate.Id == waiting)
                .ConfigureAwait(true);

            context.Entry(receipt).Property<DateTimeOffset?>("DeletedAtUtc").CurrentValue =
                Now.AddHours(1);

            await context.SaveChangesAsync().ConfigureAwait(true);
        }

        Assert.Equal(0, await CountAsync(user, ReceiptStatus.WaitingForQuota).ConfigureAwait(true));
    }

    private async Task<int> CountAsync(Guid userId, ReceiptStatus status)
    {
        await using var context = _database.CreateContext();

        return await new SqlReceiptRepository(context)
            .CountAsync(userId, status)
            .ConfigureAwait(false);
    }

    private async Task<ReceiptId> SeedAsync(Guid userId, ReceiptStatus status)
    {
        var receipt = Receipt.Upload(ReceiptId.New(), userId, Now);

        receipt.Queue(Now);

        if (status is ReceiptStatus.WaitingForQuota)
        {
            receipt.WaitForQuota(
                ReceiptWaitingReason.MonthlyFreeQuotaExhausted,
                Now,
                Now.AddDays(24));
        }

        if (status is ReceiptStatus.NeedsReview)
        {
            receipt.BeginProcessing(Now);
            receipt.CompleteExtraction(Now);
        }

        await using var context = _database.CreateContext();

        context.Receipts.Add(receipt);

        await context.SaveChangesAsync().ConfigureAwait(true);

        return receipt.Id;
    }

    private async Task<Guid> SeedUserAsync()
    {
        var id = Guid.NewGuid();
        var address = $"count-{id:N}@kvitton.test";

        await using var context = _database.CreateContext();

        context.Users.Add(new ApplicationUser(address)
        {
            Id = id,
            Email = address,
            NormalizedUserName = address.ToUpperInvariant(),
            NormalizedEmail = address.ToUpperInvariant(),
            EmailConfirmed = true,
            SecurityStamp = Guid.NewGuid().ToString("N"),
        });

        await context.SaveChangesAsync().ConfigureAwait(true);

        return id;
    }
}
