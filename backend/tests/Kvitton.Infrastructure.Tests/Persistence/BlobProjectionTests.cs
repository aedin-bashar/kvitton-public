using System.Reflection;
using Kvitton.Domain.Receipts;
using Kvitton.Infrastructure.Persistence;
using Kvitton.Infrastructure.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Xunit.Sdk;

namespace Kvitton.Infrastructure.Tests.Persistence;

public class BlobProjectionTests
{
    private static readonly MethodInfo SetOfT = typeof(DbContext)
        .GetMethods()
        .Single(method =>
            method.Name == nameof(DbContext.Set)
            && method.IsGenericMethodDefinition
            && method.GetParameters().Length == 0);

    private static KvittonDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<KvittonDbContext>()
            .UseSqlServer()
            .Options;

        return new KvittonDbContext(options);
    }

    [Fact]
    public void The_blob_columns_are_the_two_that_spec_7_3_puts_in_their_own_table()
    {
        Assert.Equal(["Content", "ThumbnailContent"], BlobColumns.All);
    }

    [Fact]
    public void The_rule_fails_the_two_queries_that_are_allowed_to_serve_the_bytes()
    {
        using var context = CreateContext();

        var image = Assert.ThrowsAny<XunitException>(() =>
            BlobColumns.AreNotSelectedBy(SqlReceiptImageStore.FullImageQuery(context, ReceiptId.New(), Guid.NewGuid())));

        var thumbnail = Assert.ThrowsAny<XunitException>(() =>
            BlobColumns.AreNotSelectedBy(SqlReceiptImageStore.ThumbnailQuery(context, ReceiptId.New(), Guid.NewGuid())));

        Assert.StartsWith("The query selects the blob column [Content].", image.Message, StringComparison.Ordinal);
        Assert.StartsWith("The query selects the blob column [ThumbnailContent].", thumbnail.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Every_table_can_be_read_whole_without_emitting_a_blob_column_except_the_blob_table()
    {
        using var context = CreateContext();

        var tables = context.Model.GetEntityTypes()
            .Where(entity => entity.FindOwnership() is null)
            .ToArray();

        Assert.Contains(tables, entity => entity.ClrType == typeof(ReceiptImage));
        Assert.Contains(tables, entity => entity.ClrType == typeof(Receipt));

        foreach (var entity in tables)
        {
            var sql = QueryFor(context, entity).ToQueryString();

            if (entity.ClrType == typeof(ReceiptImage))
            {
                Assert.Contains("[Content]", sql, StringComparison.Ordinal);
                Assert.Contains("[ThumbnailContent]", sql, StringComparison.Ordinal);
                continue;
            }

            BlobColumns.AreNotSelectedBy(sql);
        }
    }

    [Fact]
    public void A_list_page_shaped_like_the_one_P2_17_writes_emits_no_blob_column()
    {
        using var context = CreateContext();
        var userId = Guid.NewGuid();

        var page = context.Receipts
            .Where(receipt => receipt.UserId == userId)
            .OrderByDescending(receipt => receipt.CreatedAtUtc)
            .ThenByDescending(receipt => receipt.Id)
            .Skip(20)
            .Take(20)
            .Select(receipt => new
            {
                receipt.Id,
                receipt.Status,
                receipt.WaitingReason,
                receipt.CreatedAtUtc,
            });

        BlobColumns.AreNotSelectedBy(page);

        Assert.DoesNotContain("[ReceiptImages]", page.ToQueryString(), StringComparison.Ordinal);
    }

    [Fact]
    public void An_aggregate_shaped_like_a_Phase_7_insight_emits_no_blob_column()
    {
        using var context = CreateContext();
        var userId = Guid.NewGuid();

        var byMonth = context.Receipts
            .Where(receipt => receipt.UserId == userId && receipt.Status == ReceiptStatus.Confirmed)
            .GroupBy(receipt => new { receipt.CreatedAtUtc.Year, receipt.CreatedAtUtc.Month })
            .Select(month => new
            {
                month.Key.Year,
                month.Key.Month,
                Receipts = month.Count(),
            });

        BlobColumns.AreNotSelectedBy(byMonth);

        Assert.DoesNotContain("[ReceiptImages]", byMonth.ToQueryString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Loading_receipts_as_entities_emits_no_blob_column()
    {
        using var context = CreateContext();

        BlobColumns.AreNotSelectedBy(context.Receipts);
        BlobColumns.AreNotSelectedBy(context.Receipts.IgnoreQueryFilters());
    }

    [Fact]
    public void The_context_publishes_no_way_to_the_blob_table()
    {
        var published = typeof(KvittonDbContext).GetProperties()
            .Select(property => property.PropertyType)
            .Where(type => type.IsGenericType && type.GetGenericTypeDefinition() == typeof(DbSet<>))
            .Select(type => type.GetGenericArguments()[0])
            .ToArray();

        Assert.DoesNotContain(typeof(ReceiptImage), published);
        Assert.Contains(typeof(Receipt), published);
    }

    private static IQueryable QueryFor(KvittonDbContext context, IEntityType entity) =>
        (IQueryable)SetOfT.MakeGenericMethod(entity.ClrType).Invoke(context, null)!;
}
