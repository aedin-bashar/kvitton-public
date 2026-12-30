using Kvitton.Application.Receipts;
using Kvitton.Domain.Merchants;
using Kvitton.Domain.Receipts;
using Kvitton.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Kvitton.Infrastructure.Tests.Persistence;

public class SqlReceiptRepositoryTests
{
    private static readonly Guid Owner = Guid.Parse("6f1f3c1e-0000-4000-8000-00000000ab01");

    private static readonly DateTimeOffset Now = new(2026, 8, 4, 9, 30, 0, TimeSpan.Zero);

    private static KvittonDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<KvittonDbContext>()
            .UseSqlServer()
            .Options;

        return new KvittonDbContext(options);
    }

    [Fact]
    public void A_receipt_is_staged_and_not_written()
    {
        using var context = CreateContext();

        new SqlReceiptRepository(context).Add(Receipt.Upload(ReceiptId.New(), Owner, Now));

        var entry = Assert.Single(context.ChangeTracker.Entries<Receipt>());

        Assert.Equal(EntityState.Added, entry.State);
    }

    [Fact]
    public void The_staged_receipt_is_the_one_that_was_handed_over()
    {
        using var context = CreateContext();

        var receipt = Receipt.Upload(ReceiptId.New(), Owner, Now);

        new SqlReceiptRepository(context).Add(receipt);

        Assert.Same(receipt, Assert.Single(context.ChangeTracker.Entries<Receipt>()).Entity);
    }

    [Fact]
    public void A_read_is_scoped_by_the_owner_in_the_statement()
    {
        using var context = CreateContext();

        var sql = SqlReceiptRepository.OwnedReceipts(context, ReceiptId.New(), Owner).ToQueryString();

        Assert.Contains("[UserId]", sql, StringComparison.Ordinal);
        Assert.Contains("WHERE", sql, StringComparison.Ordinal);
    }

    [Fact]
    public void A_read_cannot_reach_a_soft_deleted_receipt()
    {
        using var context = CreateContext();

        var sql = SqlReceiptRepository.OwnedReceipts(context, ReceiptId.New(), Owner).ToQueryString();

        Assert.Contains("[DeletedAtUtc] IS NULL", sql, StringComparison.Ordinal);
    }

    [Fact]
    public void A_read_selects_no_blob_column()
    {
        using var context = CreateContext();

        BlobColumns.AreNotSelectedBy(SqlReceiptRepository.OwnedReceipts(context, ReceiptId.New(), Owner));
    }

    [Fact]
    public void The_duplicate_lookup_seeks_the_hash_and_joins_the_receipt()
    {
        using var context = CreateContext();

        var sql = DuplicateQuery(context).ToQueryString();

        Assert.Contains("FROM [ReceiptImages] AS", sql, StringComparison.Ordinal);
        Assert.Contains("INNER JOIN", sql, StringComparison.Ordinal);
        Assert.Contains("FROM [Receipts] AS", sql, StringComparison.Ordinal);

        Assert.Contains("[FileHash] = @fileHash", sql, StringComparison.Ordinal);
    }

    [Fact]
    public void The_duplicate_lookup_is_scoped_by_the_owner_in_the_statement()
    {
        using var context = CreateContext();

        var sql = DuplicateQuery(context).ToQueryString();

        Assert.Contains("[UserId] = ", sql, StringComparison.Ordinal);
    }

    [Fact]
    public void The_duplicate_lookup_cannot_match_a_soft_deleted_receipt()
    {
        using var context = CreateContext();

        var sql = DuplicateQuery(context).ToQueryString();

        Assert.Contains("[DeletedAtUtc] IS NULL", sql, StringComparison.Ordinal);
    }

    [Fact]
    public void The_duplicate_lookup_answers_the_earliest_match_deterministically()
    {
        using var context = CreateContext();

        var sql = DuplicateQuery(context).ToQueryString();

        Assert.Contains("ORDER BY", sql, StringComparison.Ordinal);

        var ordering = sql[sql.LastIndexOf("ORDER BY", StringComparison.Ordinal)..];

        Assert.Contains("[CreatedAtUtc]", ordering, StringComparison.Ordinal);
        Assert.Contains("[Id]", ordering, StringComparison.Ordinal);
    }

    [Fact]
    public void The_duplicate_lookup_selects_no_blob_column()
    {
        using var context = CreateContext();

        BlobColumns.AreNotSelectedBy(DuplicateQuery(context));
    }

    private static IQueryable<Kvitton.Application.Receipts.ExactDuplicateMatch> DuplicateQuery(
        KvittonDbContext context) =>
        SqlReceiptRepository.DuplicatesOf(context, FileHash.Compute("ett kvitto"u8), Owner);

    [Fact]
    public void The_list_selects_no_blob_column()
    {
        using var context = CreateContext();

        BlobColumns.AreNotSelectedBy(ListQuery(context));
    }

    [Fact]
    public void The_list_reads_only_the_columns_the_row_shows()
    {
        using var context = CreateContext();

        var sql = ListQuery(context).ToQueryString();

        var selected = sql
            .Split(Environment.NewLine)
            .First(line => line.StartsWith("SELECT", StringComparison.Ordinal));

        Assert.Contains("[Id]", selected, StringComparison.Ordinal);
        Assert.Contains("[Status]", selected, StringComparison.Ordinal);
        Assert.Contains("[WaitingReason]", selected, StringComparison.Ordinal);
        Assert.Contains("[FailureReason]", selected, StringComparison.Ordinal);
        Assert.Contains("[NextAutomaticRetryAtUtc]", selected, StringComparison.Ordinal);
        Assert.Contains("[CreatedAtUtc]", selected, StringComparison.Ordinal);

        Assert.Contains("[MerchantNameRaw]", selected, StringComparison.Ordinal);
        Assert.Contains("[TotalAmount]", selected, StringComparison.Ordinal);
        Assert.Contains("[CurrencyCode]", selected, StringComparison.Ordinal);

        Assert.DoesNotContain("[ProcessingAttemptCount]", selected, StringComparison.Ordinal);
        Assert.DoesNotContain("[LastProcessingAttemptAtUtc]", selected, StringComparison.Ordinal);
        Assert.DoesNotContain("[ConfirmedAtUtc]", selected, StringComparison.Ordinal);
    }

    [Fact]
    public void The_list_is_scoped_by_the_owner_in_the_statement()
    {
        using var context = CreateContext();

        Assert.Contains("[UserId] = ", ListQuery(context).ToQueryString(), StringComparison.Ordinal);
    }

    [Fact]
    public void The_list_cannot_show_a_soft_deleted_receipt()
    {
        using var context = CreateContext();

        Assert.Contains(
            "[DeletedAtUtc] IS NULL",
            ListQuery(context).ToQueryString(),
            StringComparison.Ordinal);
    }

    [Fact]
    public void The_total_counts_the_same_receipts_the_page_comes_from()
    {
        using var context = CreateContext();

        var matching = SqlReceiptRepository.Matching(context, Owner, ReceiptStatus.NeedsReview);

        var count = matching.ToQueryString();
        var page = SqlReceiptRepository
            .Page(matching, ReceiptListOrder.NewestFirst, skip: 0, take: 25, context.Merchants, context.Categories)
            .ToQueryString();

        Assert.Equal(WhereClauseOf(count), WhereClauseOf(page));
    }

    [Fact]
    public void A_status_filter_is_a_condition_and_not_a_filter_in_memory()
    {
        using var context = CreateContext();

        var sql = ListQuery(context, ReceiptStatus.WaitingForQuota).ToQueryString();

        Assert.Contains("[Status] = ", sql, StringComparison.Ordinal);
    }

    [Fact]
    public void No_status_filter_puts_no_status_condition_in_the_statement()
    {
        using var context = CreateContext();

        var sql = ListQuery(context).ToQueryString();

        Assert.DoesNotContain("[Status] = ", sql, StringComparison.Ordinal);
    }

    [Fact]
    public void A_category_filter_is_a_condition_in_the_statement()
    {
        using var context = CreateContext();

        var sql = ListQuery(
            context,
            category: Kvitton.Application.Receipts.ReceiptCategoryFilter.For(
                Kvitton.Domain.Categories.CategoryId.New())).ToQueryString();

        Assert.Contains("[CategoryId] = ", sql, StringComparison.Ordinal);
    }

    [Fact]
    public void The_uncategorised_filter_is_an_is_null_on_the_category()
    {
        using var context = CreateContext();

        var sql = ListQuery(
            context,
            category: Kvitton.Application.Receipts.ReceiptCategoryFilter.Uncategorised)
            .ToQueryString();

        Assert.Contains("[CategoryId] IS NULL", sql, StringComparison.Ordinal);
    }

    [Fact]
    public void No_category_filter_puts_no_category_condition_in_the_statement()
    {
        using var context = CreateContext();

        var sql = WhereClauseOf(ListQuery(context).ToQueryString());

        Assert.DoesNotContain("[CategoryId] = ", sql, StringComparison.Ordinal);
        Assert.DoesNotContain("[CategoryId] IS NULL", sql, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(ReceiptListOrder.NewestFirst, "ORDER BY [r].[CreatedAtUtc] DESC, [r].[Id] DESC")]
    [InlineData(ReceiptListOrder.OldestFirst, "ORDER BY [r].[CreatedAtUtc], [r].[Id]")]
    public void The_ordering_is_stable_and_starts_at_the_end_that_was_asked_for(
        ReceiptListOrder order,
        string expected)
    {
        using var context = CreateContext();

        var sql = ListQuery(context, order: order).ToQueryString();

        var ordering = sql[sql.LastIndexOf("ORDER BY", StringComparison.Ordinal)..];

        Assert.Equal(expected, ordering.Split(Environment.NewLine)[0].Trim());
    }

    [Fact]
    public void The_page_is_an_offset_and_a_fetch_in_the_statement()
    {
        using var context = CreateContext();

        var sql = SqlReceiptRepository
            .Page(
                SqlReceiptRepository.Matching(context, Owner, status: null),
                ReceiptListOrder.NewestFirst,
                skip: 50,
                take: 25,
                context.Merchants, context.Categories)
            .ToQueryString();

        Assert.Contains("OFFSET", sql, StringComparison.Ordinal);
        Assert.Contains("ROWS FETCH NEXT", sql, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(ReceiptListOrder.MerchantAscending)]
    [InlineData(ReceiptListOrder.MerchantDescending)]
    [InlineData(ReceiptListOrder.AmountAscending)]
    [InlineData(ReceiptListOrder.AmountDescending)]
    [InlineData(ReceiptListOrder.CurrencyAscending)]
    [InlineData(ReceiptListOrder.CurrencyDescending)]
    [InlineData(ReceiptListOrder.AddressAscending)]
    [InlineData(ReceiptListOrder.AddressDescending)]
    [InlineData(ReceiptListOrder.PurchaseDateAscending)]
    [InlineData(ReceiptListOrder.PurchaseDateDescending)]
    [InlineData(ReceiptListOrder.StatusAscending)]
    [InlineData(ReceiptListOrder.StatusDescending)]
    public void Every_table_sort_translates_before_paging_without_blobs(ReceiptListOrder order)
    {
        using var context = CreateContext();
        var query = ListQuery(context, order: order);
        var sql = query.ToQueryString();
        BlobColumns.AreNotSelectedBy(query);
        Assert.Contains("LEFT JOIN [Merchants]", sql, StringComparison.Ordinal);
        Assert.Contains("ORDER BY", sql, StringComparison.Ordinal);
        Assert.Contains("OFFSET", sql, StringComparison.Ordinal);
        Assert.Contains("[UserId] = ", sql, StringComparison.Ordinal);
        Assert.Contains("[DeletedAtUtc] IS NULL", sql, StringComparison.Ordinal);
        if (order is not ReceiptListOrder.StatusAscending and not ReceiptListOrder.StatusDescending)
        {
            Assert.Contains("CASE", sql, StringComparison.Ordinal);
            Assert.Contains("IS NULL", sql, StringComparison.Ordinal);
        }
    }

    private static IQueryable<Kvitton.Application.Receipts.ReceiptListItem> ListQuery(
        KvittonDbContext context,
        ReceiptStatus? status = null,
        ReceiptListOrder order = ReceiptListOrder.NewestFirst,
        Kvitton.Application.Receipts.ReceiptCategoryFilter category = default) =>
        SqlReceiptRepository.Page(
            SqlReceiptRepository.Matching(context, Owner, status, category),
            order,
            skip: 0,
            take: 25,
            context.Merchants,
            context.Categories);

    private static string WhereClauseOf(string sql)
    {
        var start = sql.IndexOf("WHERE", StringComparison.Ordinal);

        Assert.True(start >= 0, $"The statement has no WHERE clause:{Environment.NewLine}{sql}");

        return sql[start..].Split(Environment.NewLine)[0].Trim();
    }

    [Fact]
    public void The_queue_asks_for_queued_receipts()
    {
        using var context = CreateContext();

        var sql = SqlReceiptRepository.NextQueued(context).ToQueryString();

        Assert.Contains("[Status] = CAST(2 AS tinyint)", sql, StringComparison.Ordinal);
    }

    [Fact]
    public void The_queue_is_ordered_by_arrival_and_settled_by_the_id()
    {
        using var context = CreateContext();

        var sql = SqlReceiptRepository.NextQueued(context).ToQueryString();

        Assert.Contains("ORDER BY", sql, StringComparison.Ordinal);
        Assert.Contains("[CreatedAtUtc], ", sql, StringComparison.Ordinal);
        Assert.DoesNotContain("[UpdatedAtUtc]", sql, StringComparison.Ordinal);
    }

    [Fact]
    public void The_queue_cannot_reach_a_soft_deleted_receipt()
    {
        using var context = CreateContext();

        var sql = SqlReceiptRepository.NextQueued(context).ToQueryString();

        Assert.Contains("[DeletedAtUtc] IS NULL", sql, StringComparison.Ordinal);
    }

    [Fact]
    public void The_queue_selects_no_blob_column()
    {
        using var context = CreateContext();

        BlobColumns.AreNotSelectedBy(SqlReceiptRepository.NextQueued(context));
    }

    [Fact]
    public void The_queue_answers_a_receipt_and_its_owner()
    {
        using var context = CreateContext();

        var sql = SqlReceiptRepository.NextQueued(context).ToQueryString();

        Assert.Contains("SELECT [r].[Id], [r].[UserId]", sql, StringComparison.Ordinal);
    }

    [Fact]
    public void The_waiting_queue_asks_for_waiting_receipts()
    {
        using var context = CreateContext();

        var sql = Requeueable(context).ToQueryString();

        Assert.Contains("[Status] = CAST(4 AS tinyint)", sql, StringComparison.Ordinal);
    }

    [Fact]
    public void The_waiting_queue_takes_a_due_date_or_a_resolvable_reason()
    {
        using var context = CreateContext();

        var sql = Requeueable(context).ToQueryString();

        Assert.Contains("[WaitingReason]", sql, StringComparison.Ordinal);
        Assert.Contains("[NextAutomaticRetryAtUtc] IS NULL", sql, StringComparison.Ordinal);
        Assert.Contains("[NextAutomaticRetryAtUtc] <=", sql, StringComparison.Ordinal);
        Assert.Contains(" OR ", sql, StringComparison.Ordinal);
    }

    [Fact]
    public void The_waiting_queue_is_ordered_by_the_wait_and_settled_by_the_id()
    {
        using var context = CreateContext();

        var sql = Requeueable(context).ToQueryString();

        var ordering = sql[(sql.LastIndexOf("ORDER BY", StringComparison.Ordinal) + 8)..];

        Assert.Contains("[WaitingSinceUtc]", ordering, StringComparison.Ordinal);
        Assert.Contains("[Id]", ordering, StringComparison.Ordinal);
        Assert.DoesNotContain("[UpdatedAtUtc]", ordering, StringComparison.Ordinal);
        Assert.DoesNotContain("[CreatedAtUtc]", ordering, StringComparison.Ordinal);
    }

    [Fact]
    public void The_waiting_queue_takes_a_bounded_batch()
    {
        using var context = CreateContext();

        var sql = Requeueable(context, limit: 25).ToQueryString();

        Assert.Contains("TOP(@", sql, StringComparison.Ordinal);
        Assert.Contains("int = 25;", sql, StringComparison.Ordinal);
    }

    [Fact]
    public void The_waiting_queue_cannot_reach_a_soft_deleted_receipt()
    {
        using var context = CreateContext();

        var sql = Requeueable(context).ToQueryString();

        Assert.Contains("[DeletedAtUtc] IS NULL", sql, StringComparison.Ordinal);
    }

    [Fact]
    public void The_waiting_queue_selects_no_blob_column()
    {
        using var context = CreateContext();

        BlobColumns.AreNotSelectedBy(Requeueable(context));
    }

    [Fact]
    public void A_waiting_queue_batch_below_one_is_refused()
    {
        using var context = CreateContext();

        Assert.Throws<ArgumentOutOfRangeException>(() => Requeueable(context, limit: 0));
    }

    [Fact]
    public void The_sweep_asks_for_queued_receipts()
    {
        using var context = CreateContext();

        var sql = SqlReceiptRepository.Queued(context, limit: 100).ToQueryString();

        Assert.Contains("[Status] = CAST(2 AS tinyint)", sql, StringComparison.Ordinal);
    }

    [Fact]
    public void The_sweep_is_ordered_by_arrival_and_settled_by_the_id()
    {
        using var context = CreateContext();

        var sql = SqlReceiptRepository.Queued(context, limit: 100).ToQueryString();

        var ordering = sql[(sql.LastIndexOf("ORDER BY", StringComparison.Ordinal) + 8)..];

        Assert.Contains("[CreatedAtUtc]", ordering, StringComparison.Ordinal);
        Assert.Contains("[Id]", ordering, StringComparison.Ordinal);
        Assert.DoesNotContain("[UpdatedAtUtc]", ordering, StringComparison.Ordinal);
        Assert.DoesNotContain("[WaitingSinceUtc]", ordering, StringComparison.Ordinal);
    }

    [Fact]
    public void The_sweep_takes_a_bounded_batch()
    {
        using var context = CreateContext();

        var sql = SqlReceiptRepository.Queued(context, limit: 25).ToQueryString();

        Assert.Contains("TOP(@", sql, StringComparison.Ordinal);
        Assert.Contains("int = 25;", sql, StringComparison.Ordinal);
    }

    [Fact]
    public void The_sweep_cannot_reach_a_soft_deleted_receipt()
    {
        using var context = CreateContext();

        var sql = SqlReceiptRepository.Queued(context, limit: 100).ToQueryString();

        Assert.Contains("[DeletedAtUtc] IS NULL", sql, StringComparison.Ordinal);
    }

    [Fact]
    public void The_sweep_selects_no_blob_column()
    {
        using var context = CreateContext();

        BlobColumns.AreNotSelectedBy(SqlReceiptRepository.Queued(context, limit: 100));
    }

    [Fact]
    public void A_sweep_batch_below_one_is_refused()
    {
        using var context = CreateContext();

        Assert.Throws<ArgumentOutOfRangeException>(() => SqlReceiptRepository.Queued(context, limit: 0));
    }

    [Fact]
    public void The_fuzzy_search_is_the_same_shop_within_a_day_and_within_an_ore()
    {
        using var context = CreateContext();

        var sql = SqlReceiptRepository.FuzzyDuplicatesOf(context, Criteria()).ToQueryString();

        Assert.Contains("[MerchantId] = @", sql, StringComparison.Ordinal);
        Assert.Contains("[TransactionDate] >= @", sql, StringComparison.Ordinal);
        Assert.Contains("[TransactionDate] <= @", sql, StringComparison.Ordinal);
        Assert.Contains("[TotalAmount] >= @", sql, StringComparison.Ordinal);
        Assert.Contains("[TotalAmount] <= @", sql, StringComparison.Ordinal);
    }

    [Fact]
    public void The_fuzzy_search_is_scoped_to_one_user_and_excludes_the_receipt_it_is_for()
    {
        using var context = CreateContext();

        var sql = SqlReceiptRepository.FuzzyDuplicatesOf(context, Criteria()).ToQueryString();

        Assert.Contains("[UserId] = @", sql, StringComparison.Ordinal);

        Assert.Contains("[Id] <> @", sql, StringComparison.Ordinal);
    }

    [Fact]
    public void The_fuzzy_search_looks_only_at_confirmed_and_needs_review_receipts()
    {
        using var context = CreateContext();

        var sql = SqlReceiptRepository.FuzzyDuplicatesOf(context, Criteria()).ToQueryString();

        Assert.Contains(
            $"[Status] IN (CAST({(byte)ReceiptStatus.Confirmed} AS tinyint), "
                + $"CAST({(byte)ReceiptStatus.NeedsReview} AS tinyint))",
            sql,
            StringComparison.Ordinal);
    }

    [Fact]
    public void The_fuzzy_search_cannot_reach_a_deleted_receipt()
    {
        using var context = CreateContext();

        Assert.Contains(
            "[DeletedAtUtc] IS NULL",
            SqlReceiptRepository.FuzzyDuplicatesOf(context, Criteria()).ToQueryString(),
            StringComparison.Ordinal);
    }

    [Fact]
    public void The_fuzzy_search_is_ordered_and_its_order_is_settled_by_the_id()
    {
        using var context = CreateContext();

        var sql = SqlReceiptRepository.FuzzyDuplicatesOf(context, Criteria()).ToQueryString();

        Assert.Contains("ORDER BY", sql, StringComparison.Ordinal);
        Assert.Contains("[Id]", sql[sql.IndexOf("ORDER BY", StringComparison.Ordinal)..], StringComparison.Ordinal);
    }

    [Fact]
    public void The_fuzzy_search_selects_no_blob_column()
    {
        using var context = CreateContext();

        BlobColumns.AreNotSelectedBy(SqlReceiptRepository.FuzzyDuplicatesOf(context, Criteria()));
    }

    [Fact]
    public void The_located_receipts_read_is_scoped_by_the_owner_in_the_statement()
    {
        using var context = CreateContext();

        var sql = SqlReceiptRepository.WithLocation(context, Owner).ToQueryString();

        Assert.Contains("[UserId] = ", sql, StringComparison.Ordinal);
    }

    [Fact]
    public void The_located_receipts_read_finds_a_row_with_any_of_the_four_columns_set()
    {
        using var context = CreateContext();

        var sql = SqlReceiptRepository.WithLocation(context, Owner).ToQueryString();

        Assert.Contains("[Latitude] IS NOT NULL", sql, StringComparison.Ordinal);
        Assert.Contains("[Longitude] IS NOT NULL", sql, StringComparison.Ordinal);
        Assert.Contains("[LocationSource] IS NOT NULL", sql, StringComparison.Ordinal);
        Assert.Contains("[LocationCapturedAtUtc] IS NOT NULL", sql, StringComparison.Ordinal);
    }

    [Fact]
    public void The_located_receipts_read_cannot_reach_a_soft_deleted_receipt()
    {
        using var context = CreateContext();

        Assert.Contains(
            "[DeletedAtUtc] IS NULL",
            SqlReceiptRepository.WithLocation(context, Owner).ToQueryString(),
            StringComparison.Ordinal);
    }

    [Fact]
    public void The_located_receipts_read_selects_no_blob_column()
    {
        using var context = CreateContext();

        BlobColumns.AreNotSelectedBy(SqlReceiptRepository.WithLocation(context, Owner));
    }

    private static FuzzyDuplicateCriteria Criteria() =>
        new(
            Owner,
            ReceiptId.New(),
            MerchantId.New(),
            new DateOnly(2026, 7, 27),
            Money.From(742.50m, "SEK"));

    private static IQueryable<Receipt> Requeueable(KvittonDbContext context, int limit = 100) =>
        SqlReceiptRepository.Requeueable(
            context,
            [ReceiptWaitingReason.UserMonthlyCapReached, ReceiptWaitingReason.ProviderUnavailable],
            Now,
            limit);
}
