using Kvitton.Application.Insights;
using Kvitton.Domain.Receipts;
using Kvitton.Infrastructure.Identity;
using Kvitton.Infrastructure.Persistence;
using Kvitton.Infrastructure.Tests.Database;
using Microsoft.EntityFrameworkCore;

namespace Kvitton.Infrastructure.Tests.Persistence;

[Collection(SqlServerCollection.Name)]
public class VatInsightsReadModelTests
{
    private static readonly DateTimeOffset Noon = new(2026, 8, 27, 12, 0, 0, TimeSpan.Zero);

    private static readonly DateOnly July9 = new(2026, 7, 9);
    private static readonly DateOnly JulyFirst = new(2026, 7, 1);
    private static readonly DateOnly JulyLast = new(2026, 7, 31);

    private readonly SqlServerDatabase _database;

    public VatInsightsReadModelTests(SqlServerDatabase database) => _database = database;

    [RequiresSqlServerFact]
    public async Task A_confirmed_receipt_in_range_comes_back_with_its_tax_tip_and_flag()
    {
        var owner = await SeedUserAsync().ConfigureAwait(true);

        await SeedReceiptAsync(
                owner,
                ReceiptStatus.Confirmed,
                July9,
                tax: 8.68m,
                tip: 4.00m,
                business: true,
                vat: [(12.00m, 8.68m)])
            .ConfigureAwait(true);

        var row = Assert.Single(await ReceiptsAsync(owner, JulyFirst, JulyLast).ConfigureAwait(true));

        Assert.Equal(July9, row.Date);
        Assert.Equal(8.68m, row.TotalTax);
        Assert.Equal(4.00m, row.Tip);
        Assert.Equal("SEK", row.CurrencyCode);
        Assert.True(row.IsBusinessExpense);
    }

    [RequiresSqlServerFact]
    public async Task The_rate_lines_join_back_to_their_receipt()
    {
        var owner = await SeedUserAsync().ConfigureAwait(true);

        var id = await SeedReceiptAsync(
                owner,
                ReceiptStatus.Confirmed,
                July9,
                tax: 32.38m,
                vat: [(12.00m, 13.82m), (25.00m, 18.56m)])
            .ConfigureAwait(true);

        var lines = await RateLinesAsync(owner, JulyFirst, JulyLast).ConfigureAwait(true);

        Assert.Equal(2, lines.Count);
        Assert.All(lines, line => Assert.Equal(id, line.ReceiptId));
        Assert.Equal(
            [12.00m, 25.00m],
            lines.Select(line => line.Rate).OrderBy(rate => rate));
        Assert.Equal(32.38m, lines.Sum(line => line.Amount));
    }

    [RequiresSqlServerFact]
    public async Task Saved_receipts_of_the_caller_inside_the_range_count_without_review()
    {
        var owner = await SeedUserAsync().ConfigureAwait(true);
        var stranger = await SeedUserAsync().ConfigureAwait(true);

        await SeedReceiptAsync(owner, ReceiptStatus.NeedsReview, July9, tax: 5m, vat: [(25.00m, 5m)])
            .ConfigureAwait(true);
        await SeedReceiptAsync(owner, ReceiptStatus.Confirmed, new DateOnly(2026, 6, 30), tax: 5m,
                vat: [(25.00m, 5m)])
            .ConfigureAwait(true);
        await SeedReceiptAsync(stranger, ReceiptStatus.Confirmed, July9, tax: 5m, vat: [(25.00m, 5m)])
            .ConfigureAwait(true);

        Assert.Single(await ReceiptsAsync(owner, JulyFirst, JulyLast).ConfigureAwait(true));
        Assert.Equal(5m, Assert.Single(await RateLinesAsync(owner, JulyFirst, JulyLast).ConfigureAwait(true)).Amount);
    }

    [RequiresSqlServerFact]
    public async Task The_business_only_narrowing_reaches_both_reads()
    {
        var owner = await SeedUserAsync().ConfigureAwait(true);

        await SeedReceiptAsync(owner, ReceiptStatus.Confirmed, July9, tax: 10m, business: true,
                vat: [(25.00m, 10m)])
            .ConfigureAwait(true);
        await SeedReceiptAsync(owner, ReceiptStatus.Confirmed, July9, tax: 20m, business: false,
                vat: [(25.00m, 20m)])
            .ConfigureAwait(true);

        Assert.Equal(2, (await ReceiptsAsync(owner, JulyFirst, JulyLast).ConfigureAwait(true)).Count);

        var business = await ReceiptsAsync(owner, JulyFirst, JulyLast, businessOnly: true)
            .ConfigureAwait(true);
        var businessLines = await RateLinesAsync(owner, JulyFirst, JulyLast, businessOnly: true)
            .ConfigureAwait(true);

        Assert.True(Assert.Single(business).IsBusinessExpense);
        Assert.Equal(10m, Assert.Single(businessLines).Amount);
    }

    [RequiresSqlServerFact]
    public async Task Neither_read_takes_a_blob_column()
    {
        await using var context = _database.CreateContext();

        var receipts = SqlVatInsightsReadModel
            .Receipts(context, Guid.NewGuid(), JulyFirst, JulyLast, businessOnly: false)
            .ToQueryString();
        var lines = SqlVatInsightsReadModel
            .RateLines(context, Guid.NewGuid(), JulyFirst, JulyLast, businessOnly: false)
            .ToQueryString();

        foreach (var sql in new[] { receipts, lines })
        {
            Assert.DoesNotContain("ReceiptImages", sql, StringComparison.Ordinal);
            Assert.DoesNotContain("[Content]", sql, StringComparison.Ordinal);
            Assert.DoesNotContain("Thumbnail", sql, StringComparison.Ordinal);
        }

        Assert.Contains("ReceiptVatDetails", lines, StringComparison.Ordinal);
    }

    private async Task<IReadOnlyList<VatReceiptRow>> ReceiptsAsync(
        Guid userId,
        DateOnly from,
        DateOnly to,
        bool businessOnly = false)
    {
        await using var context = _database.CreateContext();

        return await new SqlVatInsightsReadModel(context)
            .ReadReceiptsAsync(userId, from, to, businessOnly)
            .ConfigureAwait(true);
    }

    private async Task<IReadOnlyList<VatRateLineRow>> RateLinesAsync(
        Guid userId,
        DateOnly from,
        DateOnly to,
        bool businessOnly = false)
    {
        await using var context = _database.CreateContext();

        return await new SqlVatInsightsReadModel(context)
            .ReadRateLinesAsync(userId, from, to, businessOnly)
            .ConfigureAwait(true);
    }

    private async Task<ReceiptId> SeedReceiptAsync(
        Guid userId,
        ReceiptStatus status,
        DateOnly? date,
        decimal? tax = null,
        decimal? tip = null,
        bool business = false,
        (decimal Rate, decimal Amount)[]? vat = null)
    {
        var receipt = Receipt.Upload(ReceiptId.New(), userId, Noon);

        receipt.Queue(Noon.AddSeconds(1));
        receipt.BeginProcessing(Noon.AddSeconds(2));
        receipt.RecordExtraction(
            new ReceiptReading
            {
                Merchant = ExtractedField<MerchantName>.Extracted(
                    MerchantName.From("Espresso House"),
                    0.97m,
                    "Espresso House"),
                TransactionDate = date is { } day
                    ? ExtractedField<DateOnly>.Extracted(day, 0.98m)
                    : null,
                Total = ExtractedField<Money>.Extracted(Money.From(85.00m, "SEK"), 0.98m),
                TotalTax = tax is { } t
                    ? ExtractedField<Money>.Extracted(Money.From(t, "SEK"), 0.96m)
                    : null,
                Tip = tip is { } gratuity
                    ? ExtractedField<Money>.Extracted(Money.From(gratuity, "SEK"), 0.6m)
                    : null,
                VatBreakdown =
                [
                    .. (vat ?? []).Select(line => VatBreakdown.From(line.Rate, line.Amount, 0.95m)),
                ],
            },
            Noon.AddSeconds(3));

        if (status is not ReceiptStatus.Processing)
        {
            receipt.CompleteExtraction(Noon.AddSeconds(5));
        }

        if (status is ReceiptStatus.Confirmed)
        {
            receipt.Confirm(Noon.AddSeconds(6));
        }

        if (business)
        {
            receipt.SetBusinessExpense(true, Noon.AddSeconds(7));
        }

        await using var context = _database.CreateContext();

        context.Receipts.Add(receipt);

        await context.SaveChangesAsync().ConfigureAwait(true);

        return receipt.Id;
    }

    private async Task<Guid> SeedUserAsync()
    {
        var id = Guid.NewGuid();
        var address = $"vat-insights-{id:N}@kvitton.test";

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
