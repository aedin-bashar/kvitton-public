using Kvitton.Application.Admin;
using Kvitton.Application.Receipts;
using Kvitton.Domain.Receipts;
using Kvitton.Infrastructure.Identity;
using Kvitton.Infrastructure.Persistence;
using Kvitton.Infrastructure.Tests.Database;
using Microsoft.EntityFrameworkCore;

namespace Kvitton.Infrastructure.Tests.Persistence;

[Collection(SqlServerCollection.Name)]
public class AdminReceiptReadModelTests
{
    private static readonly DateTimeOffset Noon = new(2026, 9, 15, 12, 0, 0, TimeSpan.Zero);

    private readonly SqlServerDatabase _database;

    public AdminReceiptReadModelTests(SqlServerDatabase database) => _database = database;

    [Fact]
    public void The_page_query_reads_no_blob_and_no_line_item_column()
    {
        var options = new DbContextOptionsBuilder<KvittonDbContext>().UseSqlServer().Options;
        using var context = new KvittonDbContext(options);

        var page = SqlAdminReceiptReadModel.Page(
            context,
            SqlAdminReceiptReadModel.Matching(context, status: null, userId: null),
            ReceiptListOrder.NewestFirst,
            skip: 0,
            take: 25);

        var sql = page.ToQueryString();

        BlobColumns.AreNotSelectedBy(sql);
        Assert.DoesNotContain("[ReceiptItems]", sql, StringComparison.Ordinal);
        Assert.DoesNotContain("[Description]", sql, StringComparison.Ordinal);
    }

    [RequiresSqlServerFact]
    public async Task It_filters_by_status()
    {
        var owner = Guid.NewGuid();
        await SeedUserAsync(owner).ConfigureAwait(true);
        await SeedReceiptAsync(owner, ReceiptStatus.Failed).ConfigureAwait(true);
        await SeedReceiptAsync(owner, ReceiptStatus.Failed).ConfigureAwait(true);
        await SeedReceiptAsync(owner, ReceiptStatus.WaitingForQuota).ConfigureAwait(true);

        var page = await ListAsync(Criteria(owner) with { Status = ReceiptStatus.Failed }).ConfigureAwait(true);

        Assert.Equal(2, page.TotalCount);
        Assert.All(page.Rows, row => Assert.Equal(ReceiptStatus.Failed, row.Status));
    }

    [RequiresSqlServerFact]
    public async Task It_narrows_to_one_owner_when_asked_and_spans_the_deployment_otherwise()
    {
        var mine = Guid.NewGuid();
        var theirs = Guid.NewGuid();
        await SeedUserAsync(mine).ConfigureAwait(true);
        await SeedUserAsync(theirs).ConfigureAwait(true);
        await SeedReceiptAsync(mine, ReceiptStatus.Failed).ConfigureAwait(true);
        await SeedReceiptAsync(theirs, ReceiptStatus.Failed).ConfigureAwait(true);

        var scoped = await ListAsync(Criteria(mine)).ConfigureAwait(true);
        Assert.Equal(1, scoped.TotalCount);
        Assert.All(scoped.Rows, row => Assert.Equal(mine, row.UserId));

        var wide = await ListAsync(Criteria(null) with { Status = ReceiptStatus.Failed }).ConfigureAwait(true);
        Assert.Contains(wide.Rows, row => row.UserId == mine);
        Assert.Contains(wide.Rows, row => row.UserId == theirs);
    }

    [RequiresSqlServerFact]
    public async Task It_orders_by_upload_time_and_pages()
    {
        var owner = Guid.NewGuid();
        await SeedUserAsync(owner).ConfigureAwait(true);
        var first = await SeedReceiptAsync(owner, ReceiptStatus.Failed, uploadedAt: Noon.AddHours(-3)).ConfigureAwait(true);
        var second = await SeedReceiptAsync(owner, ReceiptStatus.Failed, uploadedAt: Noon.AddHours(-2)).ConfigureAwait(true);
        var third = await SeedReceiptAsync(owner, ReceiptStatus.Failed, uploadedAt: Noon.AddHours(-1)).ConfigureAwait(true);

        var newestPage = await ListAsync(Criteria(owner) with { Take = 2 }).ConfigureAwait(true);
        Assert.Equal(3, newestPage.TotalCount);
        Assert.Equal([third, second], newestPage.Rows.Select(row => row.ReceiptId).ToArray());

        var secondPage = await ListAsync(Criteria(owner) with { Skip = 2, Take = 2 }).ConfigureAwait(true);
        Assert.Equal([first], secondPage.Rows.Select(row => row.ReceiptId).ToArray());

        var oldestFirst = await ListAsync(Criteria(owner) with { Order = ReceiptListOrder.OldestFirst, Take = 1 })
            .ConfigureAwait(true);
        Assert.Equal([first], oldestFirst.Rows.Select(row => row.ReceiptId).ToArray());
    }

    [RequiresSqlServerFact]
    public async Task A_row_carries_the_owner_email_and_the_spec_7_2_scalars()
    {
        var owner = Guid.NewGuid();
        var email = $"ops-{Guid.NewGuid():N}@kvitton.test";
        await SeedUserAsync(owner, email).ConfigureAwait(true);
        await SeedReceiptAsync(owner, ReceiptStatus.NeedsReview).ConfigureAwait(true);

        var row = Assert.Single(
            (await ListAsync(Criteria(owner)).ConfigureAwait(true)).Rows);

        Assert.Equal(email, row.Email);
        Assert.Equal("ICA Maxi", row.MerchantName);
        Assert.Equal(new DateOnly(2026, 9, 10), row.TransactionDate);
        Assert.Equal("SEK", row.CurrencyCode);
        Assert.Equal(199.00m, row.TotalAmount);
        Assert.Equal(1, row.ProcessingAttemptCount);
    }

    private static AdminReceiptListCriteria Criteria(Guid? owner) => new(
        Status: null,
        UserId: owner,
        Order: ReceiptListOrder.NewestFirst,
        Skip: 0,
        Take: 50);

    private async Task<AdminReceiptPage> ListAsync(AdminReceiptListCriteria criteria)
    {
        await using var context = _database.CreateContext();

        return await new SqlAdminReceiptReadModel(context)
            .ListAsync(criteria)
            .ConfigureAwait(true);
    }

    private async Task SeedUserAsync(Guid id, string? email = null)
    {
        email ??= $"owner-{id:N}@kvitton.test";

        await using var context = _database.CreateContext();

        context.Users.Add(new ApplicationUser(email)
        {
            Id = id,
            Email = email,
            NormalizedUserName = email.ToUpperInvariant(),
            NormalizedEmail = email.ToUpperInvariant(),
            EmailConfirmed = true,
            SecurityStamp = Guid.NewGuid().ToString("N"),
        });

        await context.SaveChangesAsync().ConfigureAwait(true);
    }

    private async Task<ReceiptId> SeedReceiptAsync(
        Guid userId,
        ReceiptStatus status,
        DateTimeOffset? uploadedAt = null)
    {
        var at = uploadedAt ?? Noon;
        var receipt = Receipt.Upload(ReceiptId.New(), userId, at);

        switch (status)
        {
            case ReceiptStatus.Uploaded:
                break;

            case ReceiptStatus.Queued:
                receipt.Queue(at);
                break;

            case ReceiptStatus.Processing:
                receipt.Queue(at);
                receipt.BeginProcessing(at.AddSeconds(1));
                break;

            case ReceiptStatus.Failed:
                receipt.Queue(at);
                receipt.BeginProcessing(at.AddSeconds(1));
                receipt.Fail(ReceiptFailureReason.ProviderError, at.AddSeconds(2));
                break;

            case ReceiptStatus.WaitingForQuota:
                receipt.Queue(at);
                receipt.WaitForQuota(ReceiptWaitingReason.MonthlyFreeQuotaExhausted, at, at.AddDays(14));
                break;

            default:
                receipt.Queue(at);
                receipt.BeginProcessing(at.AddSeconds(1));
                receipt.RecordExtraction(
                    new ReceiptReading
                    {
                        Merchant = ExtractedField<MerchantName>.Extracted(
                            MerchantName.From("ICA Maxi"), 0.97m, "ICA Maxi"),
                        TransactionDate = ExtractedField<DateOnly>.Extracted(new DateOnly(2026, 9, 10), 0.98m),
                        Total = ExtractedField<Money>.Extracted(Money.From(199.00m, "SEK"), 0.9m),
                    },
                    at.AddSeconds(2));
                receipt.CompleteExtraction(at.AddSeconds(3));

                if (status is ReceiptStatus.Confirmed)
                {
                    receipt.Confirm(at.AddSeconds(4));
                }

                break;
        }

        await using var context = _database.CreateContext();
        context.Receipts.Add(receipt);
        await context.SaveChangesAsync().ConfigureAwait(true);

        return receipt.Id;
    }
}
