using Kvitton.Application.Receipts;
using Kvitton.Domain.Merchants;
using Kvitton.Domain.Receipts;
using Kvitton.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Kvitton.Infrastructure.Tests.Persistence;

public class InsightQueryShapeTests
{
    private static readonly Guid User = Guid.NewGuid();
    private static readonly DateOnly From = new(2026, 7, 1);
    private static readonly DateOnly To = new(2026, 7, 31);

    private static readonly IReadOnlyDictionary<string, Func<KvittonDbContext, IQueryable>> Bodies =
        new Dictionary<string, Func<KvittonDbContext, IQueryable>>
        {
            ["summary/calendar/forecast — CountedReceipts"] =
                c => SqlSpendingInsightsReadModel.CountedReceipts(c, User, From, To),
            ["spending-trend — CountedDates"] =
                c => SqlSpendingInsightsReadModel.CountedDates(c, User),
            ["by-merchant new-this-month — MerchantFirstVisits"] =
                c => SqlSpendingInsightsReadModel.MerchantFirstVisits(c, User),
            ["items/top — CountedLines"] =
                c => SqlItemInsightsReadModel.CountedLines(c, User, From, To),
            ["items/price-history — PurchasesOf (all shops)"] =
                c => SqlItemInsightsReadModel.PurchasesOf(c, User, "kaffe", null),
            ["items/price-history — PurchasesOf (one shop)"] =
                c => SqlItemInsightsReadModel.PurchasesOf(c, User, "kaffe", MerchantId.New()),
            ["merchants/{id} — CountedReceipts"] =
                c => SqlMerchantInsightsReadModel.CountedReceipts(c, User, MerchantId.New()),
            ["merchants/{id} — UsualItemRows"] =
                c => SqlMerchantInsightsReadModel.UsualItemRows(c, User, MerchantId.New()),
            ["vat — Receipts"] =
                c => SqlVatInsightsReadModel.Receipts(c, User, From, To, businessOnly: false),
            ["vat — Receipts (businessOnly)"] =
                c => SqlVatInsightsReadModel.Receipts(c, User, From, To, businessOnly: true),
            ["vat — RateLines"] =
                c => SqlVatInsightsReadModel.RateLines(c, User, From, To, businessOnly: false),
            ["places/trips — CountedReceipts"] =
                c => SqlPlacesInsightsReadModel.CountedReceipts(c, User),
            ["GET /api/receipts — Page"] =
                c => SqlReceiptRepository.Page(
                    SqlReceiptRepository.Matching(c, User, ReceiptStatus.Confirmed),
                    ReceiptListOrder.NewestFirst,
                    skip: 20,
                    take: 20,
                    c.Merchants, c.Categories),
        };

    private static KvittonDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<KvittonDbContext>()
            .UseSqlServer()
            .Options;

        return new KvittonDbContext(options);
    }

    [Fact]
    public void No_insight_read_selects_a_blob_column()
    {
        using var context = CreateContext();

        foreach (var (name, body) in Bodies)
        {
            try
            {
                BlobColumns.AreNotSelectedBy(body(context));
            }
            catch (Xunit.Sdk.XunitException failure)
            {
                Assert.Fail($"{name}: {failure.Message}");
            }
        }
    }

    [Fact]
    public void No_insight_read_reaches_the_image_table()
    {
        using var context = CreateContext();

        foreach (var (name, body) in Bodies)
        {
            var sql = body(context).ToQueryString();

            Assert.False(
                sql.Contains("[ReceiptImages]", StringComparison.Ordinal),
                $"{name} reaches [ReceiptImages]:{Environment.NewLine}{sql}");
        }
    }

    [Fact]
    public void Every_insight_query_body_is_covered()
    {
        Assert.Equal(13, Bodies.Count);
    }

    [Fact]
    public void The_price_history_grouping_key_is_indexed()
    {
        using var context = CreateContext();

        var indexes = context.Model
            .FindEntityType(typeof(ReceiptItem))!
            .GetIndexes()
            .Where(i => i.Properties.Count == 1
                && i.Properties[0].Name == nameof(ReceiptItem.NormalisedName))
            .ToArray();

        Assert.Single(indexes);
    }
}
