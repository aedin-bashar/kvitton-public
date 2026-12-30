using Kvitton.Application.Receipts;
using Kvitton.Domain.Receipts;
using Kvitton.Infrastructure.Identity;
using Kvitton.Infrastructure.Persistence;
using Kvitton.Infrastructure.Persistence.Entities;
using Kvitton.Infrastructure.Tests.Database;
using Microsoft.EntityFrameworkCore;

namespace Kvitton.Infrastructure.Tests.Persistence;

[Collection(SqlServerCollection.Name)]
public class ProcessingLogTests
{
    private static readonly DateTimeOffset Noon = new(2026, 8, 10, 12, 0, 0, TimeSpan.Zero);

    private readonly SqlServerDatabase _database;

    public ProcessingLogTests(SqlServerDatabase database) => _database = database;

    [RequiresSqlServerFact]
    public async Task A_line_of_the_log_is_written_and_read_back_whole()
    {
        var owner = await SeedUserAsync().ConfigureAwait(true);
        var receiptId = await SeedReceiptAsync(owner).ConfigureAwait(true);
        var reservationId = Guid.NewGuid();

        var detail = new string('e', 4000);

        var attempt = NewProcessingAttempt.Ended(
            receiptId,
            attemptNumber: 3,
            ProcessingAttemptOutcome.ProviderError,
            Noon,
            Noon.AddMilliseconds(2750),
            reservationId,
            new string('o', 400),
            new string('c', 400),
            detail);

        await using (var context = _database.CreateContext())
        {
            new SqlReceiptProcessingAttemptStore(context).Add(attempt);

            await context.SaveChangesAsync().ConfigureAwait(true);
        }

        await using (var context = _database.CreateContext())
        {
            var row = await context.Set<ReceiptProcessingAttempt>()
                .SingleAsync(candidate => candidate.ReceiptId == receiptId)
                .ConfigureAwait(true);

            Assert.Equal(3, row.AttemptNumber);
            Assert.Equal(ProcessingAttemptOutcome.ProviderError, row.Outcome);
            Assert.Equal(Noon, row.StartedAtUtc);
            Assert.Equal(Noon.AddMilliseconds(2750), row.FinishedAtUtc);
            Assert.Equal(2750, row.DurationMs);
            Assert.Equal(reservationId, row.QuotaReservationId);

            Assert.Equal(NewProcessingAttempt.MaxErrorDetailLength, row.ErrorDetail!.Length);
            Assert.Equal(NewProcessingAttempt.MaxErrorCodeLength, row.ErrorCode!.Length);
            Assert.Equal(
                NewProcessingAttempt.MaxProviderOperationIdLength,
                row.ProviderOperationId!.Length);
        }
    }

    [RequiresSqlServerFact]
    public async Task A_receipt_read_twice_has_two_lines()
    {
        var owner = await SeedUserAsync().ConfigureAwait(true);
        var receiptId = await SeedReceiptAsync(owner).ConfigureAwait(true);

        await using (var context = _database.CreateContext())
        {
            var store = new SqlReceiptProcessingAttemptStore(context);

            store.Add(NewProcessingAttempt.Ended(
                receiptId,
                attemptNumber: 1,
                ProcessingAttemptOutcome.Throttled,
                Noon,
                Noon.AddSeconds(1)));

            store.Add(NewProcessingAttempt.Ended(
                receiptId,
                attemptNumber: 2,
                ProcessingAttemptOutcome.Succeeded,
                Noon.AddHours(1),
                Noon.AddHours(1).AddSeconds(3)));

            await context.SaveChangesAsync().ConfigureAwait(true);
        }

        await using (var context = _database.CreateContext())
        {
            var outcomes = await context.Set<ReceiptProcessingAttempt>()
                .Where(row => row.ReceiptId == receiptId)
                .OrderBy(row => row.AttemptNumber)
                .Select(row => row.Outcome)
                .ToListAsync()
                .ConfigureAwait(true);

            Assert.Equal(
                [ProcessingAttemptOutcome.Throttled, ProcessingAttemptOutcome.Succeeded],
                outcomes);
        }
    }

    [RequiresSqlServerFact]
    public async Task Deleting_a_receipt_takes_its_processing_log_with_it()
    {
        var owner = await SeedUserAsync().ConfigureAwait(true);
        var receiptId = await SeedReceiptAsync(owner).ConfigureAwait(true);

        await using (var context = _database.CreateContext())
        {
            new SqlReceiptProcessingAttemptStore(context).Add(NewProcessingAttempt.Ended(
                receiptId,
                attemptNumber: 1,
                ProcessingAttemptOutcome.Unreadable,
                Noon,
                Noon.AddSeconds(2)));

            await context.SaveChangesAsync().ConfigureAwait(true);
        }

        await using (var context = _database.CreateContext())
        {
            var receipt = await context.Receipts
                .SingleAsync(candidate => candidate.Id == receiptId)
                .ConfigureAwait(true);

            context.Receipts.Remove(receipt);

            await context.SaveChangesAsync().ConfigureAwait(true);
        }

        await using (var context = _database.CreateContext())
        {
            Assert.Empty(await context.Set<ReceiptProcessingAttempt>()
                .Where(row => row.ReceiptId == receiptId)
                .ToListAsync()
                .ConfigureAwait(true));
        }
    }

    private async Task<Guid> SeedUserAsync()
    {
        var id = Guid.NewGuid();
        var address = $"log-{id:N}@kvitton.test";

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

    private async Task<ReceiptId> SeedReceiptAsync(Guid owner)
    {
        var id = ReceiptId.New();

        await using var context = _database.CreateContext();

        var receipt = Receipt.Upload(id, owner, Noon);

        receipt.Queue(Noon);
        receipt.BeginProcessing(Noon);

        context.Receipts.Add(receipt);

        await context.SaveChangesAsync().ConfigureAwait(true);

        return id;
    }
}
