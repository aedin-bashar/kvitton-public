using Kvitton.Application.Receipts;
using Kvitton.Domain.Receipts;
using Kvitton.Infrastructure.Persistence;
using Kvitton.Infrastructure.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace Kvitton.Infrastructure.Tests.Persistence;

public class SqlReceiptDuplicateFlagStoreTests
{
    private static readonly DateTimeOffset Detected = new(2026, 7, 28, 9, 15, 0, TimeSpan.Zero);

    private static KvittonDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<KvittonDbContext>()
            .UseSqlServer()
            .Options;

        return new KvittonDbContext(options);
    }

    [Fact]
    public void A_flag_is_staged_and_not_written()
    {
        using var context = CreateContext();

        new SqlReceiptDuplicateFlagStore(context).Add(Fuzzy(ReceiptId.New(), ReceiptId.New()));

        var entry = Assert.Single(context.ChangeTracker.Entries<ReceiptDuplicateFlag>());

        Assert.Equal(EntityState.Added, entry.State);
    }

    [Fact]
    public void The_staged_row_is_what_the_detector_described()
    {
        using var context = CreateContext();

        var receipt = ReceiptId.New();
        var matched = ReceiptId.New();

        new SqlReceiptDuplicateFlagStore(context).Add(Fuzzy(receipt, matched));

        var stored = Assert.Single(context.ChangeTracker.Entries<ReceiptDuplicateFlag>()).Entity;

        Assert.Equal(receipt, stored.ReceiptId);
        Assert.Equal(matched, stored.MatchedReceiptId);
        Assert.Equal(DuplicateMatchKind.Fuzzy, stored.MatchKind);
        Assert.Equal(0.9m, stored.Score);
        Assert.Equal(Detected, stored.DetectedAtUtc);
        Assert.Equal(DuplicateResolution.Pending, stored.Resolution);
        Assert.Null(stored.ResolvedAtUtc);
    }

    [Fact]
    public void A_flag_is_required()
    {
        using var context = CreateContext();

        var store = new SqlReceiptDuplicateFlagStore(context);

        Assert.Throws<ArgumentNullException>(() => store.Add(null!));
        Assert.Empty(context.ChangeTracker.Entries<ReceiptDuplicateFlag>());
    }

    [Fact]
    public void The_read_seeks_the_flags_of_one_receipt()
    {
        using var context = CreateContext();

        var sql = SqlReceiptDuplicateFlagStore
            .MatchedBy(context, ReceiptId.New())
            .ToQueryString();

        Assert.Contains("[ReceiptDuplicateFlags]", sql, StringComparison.Ordinal);
        Assert.Contains("[ReceiptId] = @", sql, StringComparison.Ordinal);
    }

    [Fact]
    public void The_read_selects_the_matched_id_and_nothing_else()
    {
        using var context = CreateContext();

        var sql = SqlReceiptDuplicateFlagStore
            .MatchedBy(context, ReceiptId.New())
            .ToQueryString();

        Assert.Contains("[MatchedReceiptId]", sql, StringComparison.Ordinal);
        Assert.DoesNotContain("[Score]", sql, StringComparison.Ordinal);
        Assert.DoesNotContain("[Resolution]", sql, StringComparison.Ordinal);
        Assert.DoesNotContain("[MatchKind]", sql, StringComparison.Ordinal);
    }

    [Fact]
    public void Nothing_that_is_read_is_tracked()
    {
        using var context = CreateContext();

        _ = SqlReceiptDuplicateFlagStore.MatchedBy(context, ReceiptId.New()).ToQueryString();

        Assert.Empty(context.ChangeTracker.Entries<ReceiptDuplicateFlag>());
    }

    [Fact]
    public void The_read_looks_at_every_flag_whatever_was_decided_about_it()
    {
        using var context = CreateContext();

        var sql = SqlReceiptDuplicateFlagStore
            .MatchedBy(context, ReceiptId.New())
            .ToQueryString();

        Assert.DoesNotContain("[Resolution] =", sql, StringComparison.Ordinal);
    }

    [Fact]
    public void The_detail_read_answers_the_whole_row()
    {
        using var context = CreateContext();

        var sql = SqlReceiptDuplicateFlagStore
            .FiledAgainst(context, ReceiptId.New())
            .ToQueryString();

        Assert.Contains("[ReceiptDuplicateFlags]", sql, StringComparison.Ordinal);
        Assert.Contains("[ReceiptId] = @", sql, StringComparison.Ordinal);

        Assert.Contains("[MatchedReceiptId]", sql, StringComparison.Ordinal);
        Assert.Contains("[MatchKind]", sql, StringComparison.Ordinal);
        Assert.Contains("[Score]", sql, StringComparison.Ordinal);
        Assert.Contains("[DetectedAtUtc]", sql, StringComparison.Ordinal);
        Assert.Contains("[Resolution]", sql, StringComparison.Ordinal);
        Assert.Contains("[ResolvedAtUtc]", sql, StringComparison.Ordinal);
    }

    [Fact]
    public void The_detail_read_orders_by_score_and_then_by_when_it_was_found()
    {
        using var context = CreateContext();

        var sql = SqlReceiptDuplicateFlagStore
            .FiledAgainst(context, ReceiptId.New())
            .ToQueryString();

        Assert.Contains(
            "ORDER BY [r].[Score] DESC, [r].[DetectedAtUtc] DESC",
            sql,
            StringComparison.Ordinal);
    }

    [Fact]
    public void The_detail_read_filters_on_no_resolution()
    {
        using var context = CreateContext();

        var sql = SqlReceiptDuplicateFlagStore
            .FiledAgainst(context, ReceiptId.New())
            .ToQueryString();

        Assert.DoesNotContain("[Resolution] =", sql, StringComparison.Ordinal);
    }

    [Fact]
    public void The_detail_read_tracks_nothing()
    {
        using var context = CreateContext();

        _ = SqlReceiptDuplicateFlagStore.FiledAgainst(context, ReceiptId.New()).ToQueryString();

        Assert.Empty(context.ChangeTracker.Entries<ReceiptDuplicateFlag>());
    }

    [Fact]
    public void The_resolution_reads_one_pair()
    {
        using var context = CreateContext();

        var sql = SqlReceiptDuplicateFlagStore
            .PairOf(context, ReceiptId.New(), ReceiptId.New())
            .ToQueryString();

        Assert.Contains("[ReceiptId] = @", sql, StringComparison.Ordinal);
        Assert.Contains("[MatchedReceiptId] = @", sql, StringComparison.Ordinal);
    }

    [Fact]
    public void The_resolution_reads_a_row_it_can_change()
    {
        using var context = CreateContext();

        var query = SqlReceiptDuplicateFlagStore.PairOf(context, ReceiptId.New(), ReceiptId.New());

        Assert.Equal(typeof(ReceiptDuplicateFlag), query.ElementType);

        Assert.DoesNotContain(
            "AsNoTracking",
            query.Expression.ToString(),
            StringComparison.Ordinal);
    }

    private static NewDuplicateFlag Fuzzy(ReceiptId receipt, ReceiptId matched) =>
        new(
            receipt,
            matched,
            DuplicateMatchKind.Fuzzy,
            FuzzyDuplicateCriteria.BestScore,
            Detected,
            DuplicateResolution.Pending,
            ResolvedAtUtc: null);
}
