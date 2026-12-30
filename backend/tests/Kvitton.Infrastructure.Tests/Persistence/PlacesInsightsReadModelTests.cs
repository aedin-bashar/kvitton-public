using Kvitton.Application;
using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Geocoding;
using Kvitton.Application.Insights;
using Kvitton.Application.Merchants;
using Kvitton.Domain.Merchants;
using Kvitton.Domain.Receipts;
using Kvitton.Infrastructure.Identity;
using Kvitton.Infrastructure.Persistence;
using Kvitton.Infrastructure.Tests.Database;
using Kvitton.Infrastructure.Time;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Kvitton.Infrastructure.Tests.Persistence;

[Collection(SqlServerCollection.Name)]
public class PlacesInsightsReadModelTests
{
    private static readonly DateTimeOffset Noon = new(2026, 8, 28, 12, 0, 0, TimeSpan.Zero);

    private readonly SqlServerDatabase _database;

    public PlacesInsightsReadModelTests(SqlServerDatabase database) => _database = database;

    [RequiresSqlServerTheory]
    [InlineData("IKEA MALMÖ", "Kulthusgatan 1, 21586 Malmö", "55.552841", "12.986351")]
    [InlineData("Stadium Outlet", "JÄGERSRO CENTER, 21375 Malmö", "55.569874", "13.058517")]
    [InlineData("Dressmann AB(329)", "214 32 MALMÖ", "55.605056", "13.003215")]
    public async Task A_cached_address_miss_becomes_a_pin_for_the_original_receipt(
        string name, string address, string latitude, string longitude)
    {
        var owner = await SeedUserAsync();
        var postalOnly = Merchant.IsPostalLocality(address);
        var shop = await SeedMerchantAsync(name, exactName: postalOnly);
        await SeedReceiptAsync(owner, ReceiptStatus.NeedsReview, new DateOnly(2026, 10, 18), 1495m, shop);
        await using var context = _database.CreateContext();
        await using var transaction = await context.Database.BeginTransactionAsync();
        var stored = await context.Merchants.SingleAsync(m => m.Id == shop.Id);
        stored.DescribeAddress(address, null, null, null);
        stored.RecordGeocodeNotFound();
        await context.SaveChangesAsync();
        context.ChangeTracker.Clear();

        var services = new ServiceCollection();
        services.AddKvittonApplication();
        services.AddSingleton<IMerchantRepository>(new SqlMerchantRepository(context));
        services.AddSingleton<IUnitOfWork>(new KvittonUnitOfWork(context));
        services.AddSingleton<IPlacesInsightsReadModel>(new SqlPlacesInsightsReadModel(context));
        services.AddSingleton<IClock>(new SystemClock(TimeProvider.System));
        services.AddSingleton<IGeocoder>(new AddressLookup());
        services.AddSingleton<IHomeLocationReader>(new AddressLookup());
        await using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        var dispatcher = scope.ServiceProvider.GetRequiredService<IDispatcher>();
        var report = new GetPlacesInsights(owner);
        Assert.Empty((await dispatcher.SendAsync(report)).Value.Pins);

        await dispatcher.SendAsync(new GeocodePendingMerchants());
        context.ChangeTracker.Clear();
        var pin = Assert.Single((await dispatcher.SendAsync(report)).Value.Pins);
        Assert.Equal(shop.Id, pin.MerchantId);
        Assert.Equal("Malmö", pin.City, ignoreCase: true);
        if (postalOnly)
        {
            var resolved = await context.Merchants.AsNoTracking().SingleAsync(m => m.Id == shop.Id);
            Assert.Equal("Stora Exempels väg", resolved.Address);
            Assert.Equal("214 32", resolved.PostalCode);
            Assert.Equal("SE", resolved.Country?.Value);
            Assert.Empty((await dispatcher.SendAsync(new GetPlacesInsights(Guid.NewGuid()))).Value.Pins);
        }
        Assert.Equal(1495m, pin.TotalSpent);
        Assert.Equal(decimal.Parse(latitude, System.Globalization.CultureInfo.InvariantCulture), pin.Latitude);
        Assert.Equal(decimal.Parse(longitude, System.Globalization.CultureInfo.InvariantCulture), pin.Longitude);
        var remaining = await new SqlMerchantRepository(context).FindPendingGeocodingAsync(100);
        Assert.DoesNotContain(remaining, m => m.Id == shop.Id);
    }

    private sealed class AddressLookup : IGeocoder, IHomeLocationReader
    {
        public Task<HomeLocationLookup> FindAsync(Guid userId, CancellationToken cancellationToken = default) =>
            Task.FromResult(HomeLocationLookup.NotSet);

        public Task<GeocodeResult> GeocodeAsync(GeocodeQuery query, CancellationToken cancellationToken = default) =>
            Task.FromResult(query switch
            {
                { Street: "Kulthusgatan 1", PostalCode: "21586", City: "Malmö" } => GeocodeResult.Success(55.5528409m, 12.9863509m),
                { Street: "JÄGERSRO CENTER", PostalCode: "21375", City: "Malmö" } => GeocodeResult.Success(55.5698743m, 13.0585169m),
                { ShopName: "Dressmann", Street: null, PostalCode: "214 32", City: "MALMÖ", Country.Value: "SE" } =>
                    GeocodeResult.Success(55.6050558m, 13.0032146m, "Stora Exempels väg"),
                _ => GeocodeResult.NotFound(),
            });
    }

    [RequiresSqlServerFact]
    public async Task A_confirmed_receipt_comes_back_with_the_columns_the_view_folds()
    {
        var owner = await SeedUserAsync().ConfigureAwait(true);
        var shop = await SeedMerchantAsync("ICA Maxi Lindhagen").ConfigureAwait(true);

        await SeedReceiptAsync(owner, ReceiptStatus.Confirmed, new DateOnly(2026, 7, 9), 484.00m, shop)
            .ConfigureAwait(true);

        var row = Assert.Single(await ReadAsync(owner).ConfigureAwait(true));

        Assert.Equal(shop.Id, row.MerchantId);
        Assert.Equal(new DateOnly(2026, 7, 9), row.Date);
        Assert.Equal(484.00m, row.Total);
        Assert.Equal("SEK", row.CurrencyCode);
    }

    [RequiresSqlServerFact]
    public async Task Automatically_saved_receipts_are_available_to_places_without_review()
    {
        var owner = await SeedUserAsync().ConfigureAwait(true);
        var shop = await SeedMerchantAsync("Willys Hornsberg").ConfigureAwait(true);

        await SeedReceiptAsync(owner, ReceiptStatus.NeedsReview, new DateOnly(2026, 7, 9), 100m, shop)
            .ConfigureAwait(true);

        Assert.Equal(shop.Id, Assert.Single(await ReadAsync(owner).ConfigureAwait(true)).MerchantId);
    }

    [RequiresSqlServerFact]
    public async Task Somebody_else_s_receipts_are_in_no_map_of_mine()
    {
        var owner = await SeedUserAsync().ConfigureAwait(true);
        var stranger = await SeedUserAsync().ConfigureAwait(true);
        var shop = await SeedMerchantAsync("Hemköp Fridhemsplan").ConfigureAwait(true);

        await SeedReceiptAsync(stranger, ReceiptStatus.Confirmed, new DateOnly(2026, 7, 9), 100m, shop)
            .ConfigureAwait(true);

        Assert.Empty(await ReadAsync(owner).ConfigureAwait(true));
    }

    [RequiresSqlServerFact]
    public async Task A_receipt_with_no_transaction_date_still_comes_back()
    {
        var owner = await SeedUserAsync().ConfigureAwait(true);
        var shop = await SeedMerchantAsync("Coop Konsum").ConfigureAwait(true);

        await SeedReceiptAsync(owner, ReceiptStatus.Confirmed, date: null, 100m, shop)
            .ConfigureAwait(true);

        var row = Assert.Single(await ReadAsync(owner).ConfigureAwait(true));

        Assert.Null(row.Date);
        Assert.Equal(shop.Id, row.MerchantId);
    }

    [RequiresSqlServerFact]
    public async Task A_receipt_with_no_merchant_comes_back_with_no_merchant()
    {
        var owner = await SeedUserAsync().ConfigureAwait(true);

        await SeedReceiptAsync(owner, ReceiptStatus.Confirmed, new DateOnly(2026, 7, 9), 60m, shop: null)
            .ConfigureAwait(true);

        Assert.Null(Assert.Single(await ReadAsync(owner).ConfigureAwait(true)).MerchantId);
    }

    [RequiresSqlServerFact]
    public async Task The_read_takes_no_blob_column()
    {
        await using var context = _database.CreateContext();

        var sql = SqlPlacesInsightsReadModel
            .CountedReceipts(context, Guid.NewGuid())
            .ToQueryString();

        Assert.DoesNotContain("ReceiptImages", sql, StringComparison.Ordinal);
        Assert.DoesNotContain("[Content]", sql, StringComparison.Ordinal);
        Assert.DoesNotContain("Thumbnail", sql, StringComparison.Ordinal);
        Assert.Contains("Receipts", sql, StringComparison.Ordinal);
    }

    [RequiresSqlServerFact]
    public async Task Explicit_period_excludes_other_months_undated_and_other_owners()
    {
        var owner = await SeedUserAsync();
        var stranger = await SeedUserAsync();
        var shop = await SeedMerchantAsync("Period shop");
        await SeedReceiptAsync(owner, ReceiptStatus.NeedsReview, new DateOnly(2026, 7, 1), 10m, shop);
        await SeedReceiptAsync(owner, ReceiptStatus.Confirmed, new DateOnly(2026, 7, 31), 20m, shop);
        await SeedReceiptAsync(owner, ReceiptStatus.Confirmed, new DateOnly(2026, 8, 1), 30m, shop);
        await SeedReceiptAsync(owner, ReceiptStatus.Confirmed, null, 40m, shop);
        await SeedReceiptAsync(stranger, ReceiptStatus.Confirmed, new DateOnly(2026, 7, 15), 999m, shop);
        await using var context = _database.CreateContext();
        var rows = await new SqlPlacesInsightsReadModel(context).ReadAsync(owner,
            from: new DateOnly(2026, 7, 1), to: new DateOnly(2026, 7, 31));
        Assert.Equal(2, rows.Count);
        Assert.Equal(30m, rows.Sum(row => row.Total));
        Assert.Equal(4, (await ReadAsync(owner)).Count);
    }

    private async Task<IReadOnlyList<PlaceReceiptRow>> ReadAsync(Guid userId)
    {
        await using var context = _database.CreateContext();

        return await new SqlPlacesInsightsReadModel(context).ReadAsync(userId).ConfigureAwait(true);
    }

    private async Task<Merchant> SeedMerchantAsync(string name, bool exactName = false)
    {
        var merchant = Merchant.FirstSeen(
            MerchantName.From(exactName ? name : $"{name} {Guid.NewGuid():N}"),
            Noon);

        await using var context = _database.CreateContext();

        context.Merchants.Add(merchant);

        await context.SaveChangesAsync().ConfigureAwait(true);

        return merchant;
    }

    private async Task<ReceiptId> SeedReceiptAsync(
        Guid userId,
        ReceiptStatus status,
        DateOnly? date,
        decimal total,
        Merchant? shop)
    {
        var merchantName = shop?.CanonicalName ?? "Torghandel";
        var receipt = Receipt.Upload(ReceiptId.New(), userId, Noon);

        receipt.Queue(Noon.AddSeconds(1));
        receipt.BeginProcessing(Noon.AddSeconds(2));
        receipt.RecordExtraction(
            new ReceiptReading
            {
                Merchant = ExtractedField<MerchantName>.Extracted(
                    MerchantName.From(merchantName),
                    0.97m,
                    merchantName),
                TransactionDate = date is { } day
                    ? ExtractedField<DateOnly>.Extracted(day, 0.98m)
                    : null,
                Total = ExtractedField<Money>.Extracted(Money.From(total, "SEK"), 0.98m),
            },
            Noon.AddSeconds(3));

        await using var context = _database.CreateContext();

        if (shop is not null)
        {
            receipt.FileUnder(
                await context.Merchants.SingleAsync(m => m.Id == shop.Id).ConfigureAwait(true),
                Noon.AddSeconds(4));
        }

        receipt.CompleteExtraction(Noon.AddSeconds(5));

        if (status is ReceiptStatus.Confirmed)
        {
            receipt.Confirm(Noon.AddSeconds(6));
        }

        context.Receipts.Add(receipt);

        await context.SaveChangesAsync().ConfigureAwait(true);

        return receipt.Id;
    }

    private async Task<Guid> SeedUserAsync()
    {
        var id = Guid.NewGuid();
        var address = $"places-insights-{id:N}@kvitton.test";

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
