using Kvitton.Domain.Receipts;
using Kvitton.Infrastructure.Identity;
using Kvitton.Infrastructure.Tests.Database;
using Microsoft.EntityFrameworkCore;

namespace Kvitton.Infrastructure.Tests.Persistence;

[Collection(SqlServerCollection.Name)]
public class ReceiptExtractedDataRoundTripTests
{
    private static readonly DateTimeOffset Noon = new(2026, 7, 25, 12, 0, 0, TimeSpan.Zero);

    private readonly SqlServerDatabase _database;

    public ReceiptExtractedDataRoundTripTests(SqlServerDatabase database) => _database = database;

    [RequiresSqlServerFact]
    public async Task A_reading_survives_the_round_trip_whole()
    {
        var owner = await SeedUserAsync().ConfigureAwait(true);
        var id = await SeedReadAsync(owner).ConfigureAwait(true);

        var stored = await ReadAsync(id).ConfigureAwait(true);

        Assert.Equal("WILLY:S", stored.Merchant!.Value.Value);
        Assert.Equal(0.971m, stored.Merchant.Confidence);
        Assert.Equal("WILLY:S", stored.Merchant.OriginalText);
        Assert.False(stored.Merchant.WasUserCorrected);

        Assert.Equal(new DateOnly(2026, 7, 25), stored.TransactionDate!.Value);
        Assert.Equal(0.983m, stored.TransactionDate.Confidence);

        Assert.Equal(new TimeOnly(11, 16), stored.TransactionTime!.Value);

        Assert.Equal(Money.From(53.41m, "SEK"), stored.Total!.Value);
        Assert.Equal(Money.From(3.03m, "SEK"), stored.TotalTax!.Value);
        Assert.Equal("SEK", stored.CurrencyCode);

        Assert.Null(stored.Subtotal);
        Assert.Null(stored.Tip);
    }

    [RequiresSqlServerFact]
    public async Task The_merchant_s_matching_key_comes_back_without_a_column_holding_it()
    {
        var owner = await SeedUserAsync().ConfigureAwait(true);
        var id = await SeedReadAsync(owner).ConfigureAwait(true);

        var stored = await ReadAsync(id).ConfigureAwait(true);

        Assert.Equal("willy s", stored.Merchant!.Value.NormalisedKey);
    }

    [RequiresSqlServerFact]
    public async Task The_line_items_come_back_in_their_printed_order()
    {
        var owner = await SeedUserAsync().ConfigureAwait(true);
        var id = await SeedReadAsync(owner).ConfigureAwait(true);

        var stored = await ReadAsync(id).ConfigureAwait(true);

        Assert.Collection(
            stored.Items,
            first =>
            {
                Assert.Equal("BANAN", first.Description);
                Assert.Equal(1.24m, first.Quantity);
                Assert.Equal(14.90m, first.TotalPrice);
                Assert.Equal(0.94m, first.Confidence);
                Assert.Equal(0, first.SortOrder);
                Assert.False(first.WasUserCorrected);
            },
            second =>
            {
                Assert.Equal("ÄGG FRIGÅENDE 12P", second.Description);
                Assert.Equal(1, second.SortOrder);
            });
    }

    [RequiresSqlServerFact]
    public async Task The_grouping_key_is_written_to_its_own_column()
    {
        var owner = await SeedUserAsync().ConfigureAwait(true);
        var id = await SeedReadAsync(owner).ConfigureAwait(true);

        await using var context = _database.CreateContext();

        var keys = await context.Database
            .SqlQuery<string?>(
                $"""
                 SELECT [NormalisedName] AS [Value] FROM [ReceiptItems]
                 WHERE [ReceiptId] = {id.Value} ORDER BY [SortOrder]
                 """)
            .ToListAsync()
            .ConfigureAwait(true);

        Assert.Equal(["banan", "ägg frigående"], keys);
    }

    [RequiresSqlServerFact]
    public async Task The_vat_breakdown_survives_the_round_trip()
    {
        var owner = await SeedUserAsync().ConfigureAwait(true);
        var id = await SeedReadAsync(owner).ConfigureAwait(true);

        await using var context = _database.CreateContext();

        var stored = await context.Receipts
            .AsNoTracking()
            .SingleAsync(receipt => receipt.Id == id)
            .ConfigureAwait(true);

        var line = Assert.Single(stored.VatBreakdown);

        Assert.Equal(6.00m, line.Rate);
        Assert.Equal(3.03m, line.Amount);
        Assert.Equal(0.965m, line.Confidence);

        Assert.False(stored.IsBusinessExpense);
    }

    [RequiresSqlServerFact]
    public async Task A_correction_is_written_and_read_back_as_a_correction()
    {
        var owner = await SeedUserAsync().ConfigureAwait(true);
        var id = await SeedReadAsync(owner).ConfigureAwait(true);

        await using (var context = _database.CreateContext())
        {
            var receipt = await context.Receipts
                .Include(r => r.Items)
                .SingleAsync(r => r.Id == id)
                .ConfigureAwait(true);

            receipt.UpdateExtractedData(
                new ReceiptCorrections
                {
                    Merchant = MerchantName.From("Willys Katrinelund"),
                    TransactionDate = receipt.TransactionDate!.Value,
                    CurrencyCode = "SEK",
                    Total = 53.41m,
                    Items = [new ReceiptItemCorrection(
                        receipt.Items[0].Id,
                        ReceiptItemValues.From("BANAN EKO", quantity: 1.24m, totalPrice: 14.90m))],
                },
                Noon.AddMinutes(9));

            await context.SaveChangesAsync().ConfigureAwait(true);
        }

        var stored = await ReadAsync(id).ConfigureAwait(true);

        Assert.Equal("Willys Katrinelund", stored.Merchant!.Value.Value);
        Assert.True(stored.Merchant.WasUserCorrected);

        Assert.Equal(0.971m, stored.Merchant.Confidence);

        Assert.False(stored.TransactionDate!.WasUserCorrected);

        Assert.Null(stored.TransactionTime);
        Assert.Null(stored.TotalTax);

        var line = Assert.Single(stored.Items);

        Assert.Equal("BANAN EKO", line.Description);
        Assert.True(line.WasUserCorrected);
    }

    [RequiresSqlServerFact]
    public async Task A_line_left_out_of_a_correction_is_deleted_from_the_table()
    {
        var owner = await SeedUserAsync().ConfigureAwait(true);
        var id = await SeedReadAsync(owner).ConfigureAwait(true);

        await using (var context = _database.CreateContext())
        {
            var receipt = await context.Receipts
                .Include(r => r.Items)
                .SingleAsync(r => r.Id == id)
                .ConfigureAwait(true);

            receipt.UpdateExtractedData(new ReceiptCorrections(), Noon.AddMinutes(9));

            await context.SaveChangesAsync().ConfigureAwait(true);
        }

        await using var reader = _database.CreateContext();

        var remaining = await reader.Database
            .SqlQuery<int>($"SELECT COUNT(*) AS Value FROM ReceiptItems WHERE ReceiptId = {id.Value}")
            .SingleAsync()
            .ConfigureAwait(true);

        Assert.Equal(0, remaining);
    }

    [RequiresSqlServerFact]
    public async Task Reading_a_receipt_with_its_lines_still_touches_no_image_bytes()
    {
        await using var context = _database.CreateContext();

        var sql = context.Receipts.Include(receipt => receipt.Items).ToQueryString();

        Assert.DoesNotContain("ReceiptImages", sql, StringComparison.Ordinal);
        Assert.DoesNotContain("[Content]", sql, StringComparison.Ordinal);
        Assert.Contains("ReceiptItems", sql, StringComparison.Ordinal);
    }

    private async Task<Receipt> ReadAsync(ReceiptId id)
    {
        await using var context = _database.CreateContext();

        return await context.Receipts
            .AsNoTracking()
            .Include(receipt => receipt.Items.OrderBy(item => item.SortOrder))
            .SingleAsync(receipt => receipt.Id == id)
            .ConfigureAwait(true);
    }

    private async Task<Guid> SeedUserAsync()
    {
        var id = Guid.NewGuid();
        var address = $"review-{id:N}@kvitton.test";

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

    private async Task<ReceiptId> SeedReadAsync(Guid userId)
    {
        var receipt = Receipt.Upload(ReceiptId.New(), userId, Noon);

        receipt.Queue(Noon);
        receipt.BeginProcessing(Noon.AddSeconds(10));
        receipt.RecordExtraction(
            new ReceiptReading
            {
                Merchant = ExtractedField<MerchantName>.Extracted(
                    MerchantName.From("WILLY:S"),
                    0.971m,
                    "WILLY:S"),
                TransactionDate = ExtractedField<DateOnly>.Extracted(
                    new DateOnly(2026, 7, 25),
                    0.983m),
                TransactionTime = ExtractedField<TimeOnly>.Extracted(new TimeOnly(11, 16), 0.955m),
                TotalTax = ExtractedField<Money>.Extracted(Money.From(3.03m, "SEK"), 0.965m),
                Total = ExtractedField<Money>.Extracted(Money.From(53.41m, "SEK"), 0.979m),
                Items =
                [
                    new(ReceiptItemValues.From("BANAN", quantity: 1.24m, totalPrice: 14.90m), 0.94m),
                    new(ReceiptItemValues.From("ÄGG FRIGÅENDE 12P", totalPrice: 38.51m), 0.91m),
                ],
                VatBreakdown = [VatBreakdown.From(6.00m, 3.03m, 0.965m)],
            },
            Noon.AddSeconds(15));
        receipt.CompleteExtraction(Noon.AddSeconds(16));

        await using var context = _database.CreateContext();

        context.Receipts.Add(receipt);

        await context.SaveChangesAsync().ConfigureAwait(true);

        return receipt.Id;
    }
}
