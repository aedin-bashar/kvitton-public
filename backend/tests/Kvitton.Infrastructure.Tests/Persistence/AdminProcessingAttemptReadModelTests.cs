using Kvitton.Application.Admin;
using Kvitton.Application.Receipts;
using Kvitton.Domain.Receipts;
using Kvitton.Infrastructure.Identity;
using Kvitton.Infrastructure.Persistence;
using Kvitton.Infrastructure.Persistence.Entities;
using Kvitton.Infrastructure.Tests.Database;
using Microsoft.EntityFrameworkCore;

namespace Kvitton.Infrastructure.Tests.Persistence;

[Collection(SqlServerCollection.Name)]
public class AdminProcessingAttemptReadModelTests
{
    private static readonly DateTimeOffset Noon = new(2026, 5, 15, 12, 0, 0, TimeSpan.Zero);

    private readonly SqlServerDatabase _database;

    public AdminProcessingAttemptReadModelTests(SqlServerDatabase database) => _database = database;

    [Fact]
    public void The_page_query_reads_no_error_detail_blob_or_line_item_column()
    {
        var options = new DbContextOptionsBuilder<KvittonDbContext>().UseSqlServer().Options;
        using var context = new KvittonDbContext(options);

        var page = SqlAdminProcessingAttemptReadModel.Page(
            SqlAdminProcessingAttemptReadModel.ApplyOutcome(
                SqlAdminProcessingAttemptReadModel.Window(context, receiptId: null, fromUtc: null, toUtc: null),
                outcome: null),
            ReceiptListOrder.NewestFirst,
            skip: 0,
            take: 25);

        var sql = page.ToQueryString();

        BlobColumns.AreNotSelectedBy(sql);
        Assert.DoesNotContain("[ErrorDetail]", sql, StringComparison.Ordinal);
        Assert.DoesNotContain("[ReceiptImages]", sql, StringComparison.Ordinal);
        Assert.DoesNotContain("[ReceiptItems]", sql, StringComparison.Ordinal);
    }

    [RequiresSqlServerFact]
    public async Task It_filters_by_outcome_but_the_window_counts_do_not()
    {
        var receipt = await SeedReceiptAsync().ConfigureAwait(true);
        await SeedAttemptAsync(receipt, 1, ProcessingAttemptOutcome.Succeeded).ConfigureAwait(true);
        await SeedAttemptAsync(receipt, 2, ProcessingAttemptOutcome.ProviderError).ConfigureAwait(true);
        await SeedAttemptAsync(receipt, 3, ProcessingAttemptOutcome.Succeeded).ConfigureAwait(true);

        var page = await ListAsync(Criteria(receipt) with { Outcome = ProcessingAttemptOutcome.ProviderError })
            .ConfigureAwait(true);

        Assert.Equal(1, page.TotalCount);
        Assert.All(page.Rows, row => Assert.Equal(ProcessingAttemptOutcome.ProviderError, row.Outcome));

        Assert.Equal(3, page.WindowOutcomeCounts.Sum(entry => entry.Count));
        Assert.Equal(
            2,
            page.WindowOutcomeCounts
                .Single(entry => entry.Outcome == ProcessingAttemptOutcome.Succeeded)
                .Count);
    }

    [RequiresSqlServerFact]
    public async Task It_bounds_the_start_time_and_pages_by_it()
    {
        var receipt = await SeedReceiptAsync().ConfigureAwait(true);
        await SeedAttemptAsync(receipt, 1, ProcessingAttemptOutcome.Succeeded, at: Noon.AddDays(-3)).ConfigureAwait(true);
        await SeedAttemptAsync(receipt, 2, ProcessingAttemptOutcome.Succeeded, at: Noon.AddDays(-2)).ConfigureAwait(true);
        await SeedAttemptAsync(receipt, 3, ProcessingAttemptOutcome.Succeeded, at: Noon.AddDays(-1)).ConfigureAwait(true);

        var windowed = await ListAsync(
                Criteria(receipt) with { FromUtc = Noon.AddDays(-2), ToUtc = Noon.AddHours(-1) })
            .ConfigureAwait(true);

        Assert.Equal(2, windowed.TotalCount);
        Assert.Equal([2, 3], windowed.Rows.Select(row => row.AttemptNumber).Order().ToArray());

        var oldestFirst = await ListAsync(
                Criteria(receipt) with { Order = ReceiptListOrder.OldestFirst, Take = 1 })
            .ConfigureAwait(true);
        Assert.Equal(1, Assert.Single(oldestFirst.Rows).AttemptNumber);
    }

    [RequiresSqlServerFact]
    public async Task A_row_carries_spec_7_8_scalars_and_the_deployment_is_spanned_when_no_receipt_is_named()
    {
        var mine = await SeedReceiptAsync().ConfigureAwait(true);
        var theirs = await SeedReceiptAsync().ConfigureAwait(true);
        await SeedAttemptAsync(mine, 1, ProcessingAttemptOutcome.ProviderError, operationId: "op-42", errorCode: "boom")
            .ConfigureAwait(true);
        await SeedAttemptAsync(theirs, 1, ProcessingAttemptOutcome.Succeeded).ConfigureAwait(true);

        var scoped = Assert.Single((await ListAsync(Criteria(mine)).ConfigureAwait(true)).Rows);
        Assert.Equal(mine, scoped.ReceiptId);
        Assert.Equal("op-42", scoped.ProviderOperationId);
        Assert.Equal("boom", scoped.ErrorCode);
        Assert.Equal(1234, scoped.DurationMs);

        var wide = await ListAsync(Criteria(null)).ConfigureAwait(true);
        Assert.Contains(wide.Rows, row => row.ReceiptId == mine);
        Assert.Contains(wide.Rows, row => row.ReceiptId == theirs);
    }

    private static AdminProcessingAttemptCriteria Criteria(ReceiptId? receipt) => new(
        Outcome: null,
        ReceiptId: receipt?.Value,
        FromUtc: null,
        ToUtc: null,
        Order: ReceiptListOrder.NewestFirst,
        Skip: 0,
        Take: 50);

    private async Task<AdminProcessingAttemptPage> ListAsync(AdminProcessingAttemptCriteria criteria)
    {
        await using var context = _database.CreateContext();

        return await new SqlAdminProcessingAttemptReadModel(context)
            .ListAsync(criteria)
            .ConfigureAwait(true);
    }

    private async Task<ReceiptId> SeedReceiptAsync()
    {
        var owner = Guid.NewGuid();
        var email = $"owner-{owner:N}@kvitton.test";

        await using var context = _database.CreateContext();

        context.Users.Add(new ApplicationUser(email)
        {
            Id = owner,
            Email = email,
            NormalizedUserName = email.ToUpperInvariant(),
            NormalizedEmail = email.ToUpperInvariant(),
            EmailConfirmed = true,
            SecurityStamp = Guid.NewGuid().ToString("N"),
        });

        var receipt = Receipt.Upload(ReceiptId.New(), owner, Noon);
        receipt.Queue(Noon);
        context.Receipts.Add(receipt);

        await context.SaveChangesAsync().ConfigureAwait(true);

        return receipt.Id;
    }

    private async Task SeedAttemptAsync(
        ReceiptId receipt,
        int attemptNumber,
        ProcessingAttemptOutcome outcome,
        DateTimeOffset? at = null,
        string? operationId = null,
        string? errorCode = null)
    {
        var started = at ?? Noon;

        await using var context = _database.CreateContext();

        context.Set<ReceiptProcessingAttempt>().Add(new ReceiptProcessingAttempt
        {
            Id = Guid.NewGuid(),
            ReceiptId = receipt,
            AttemptNumber = attemptNumber,
            StartedAtUtc = started,
            FinishedAtUtc = started.AddSeconds(2),
            Outcome = outcome,
            ProviderOperationId = operationId,
            ErrorCode = errorCode,
            ErrorDetail = errorCode is null ? null : "the provider said no",
            DurationMs = 1234,
        });

        await context.SaveChangesAsync().ConfigureAwait(true);
    }
}
