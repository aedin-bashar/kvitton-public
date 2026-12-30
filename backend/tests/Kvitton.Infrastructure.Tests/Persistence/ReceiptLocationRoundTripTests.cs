using Kvitton.Domain.Receipts;
using Kvitton.Infrastructure.Identity;
using Kvitton.Infrastructure.Persistence;
using Kvitton.Infrastructure.Tests.Database;
using Microsoft.EntityFrameworkCore;

namespace Kvitton.Infrastructure.Tests.Persistence;

[Collection(SqlServerCollection.Name)]
public class ReceiptLocationRoundTripTests
{
    private static readonly DateTimeOffset Noon = new(2026, 8, 26, 12, 0, 0, TimeSpan.Zero);

    private readonly SqlServerDatabase _database;

    public ReceiptLocationRoundTripTests(SqlServerDatabase database) => _database = database;

    [RequiresSqlServerFact]
    public async Task A_device_coordinate_survives_the_round_trip()
    {
        var owner = await SeedUserAsync().ConfigureAwait(true);

        var receipt = Receipt.Upload(ReceiptId.New(), owner, Noon);

        receipt.RecordDeviceLocation(59.3293m, 18.0686m, Noon.AddSeconds(1));

        await using (var context = _database.CreateContext())
        {
            context.Receipts.Add(receipt);

            await context.SaveChangesAsync().ConfigureAwait(true);
        }

        await using var reader = _database.CreateContext();

        var stored = await reader.Receipts
            .AsNoTracking()
            .SingleAsync(r => r.Id == receipt.Id)
            .ConfigureAwait(true);

        Assert.Equal(59.3293m, stored.Latitude);
        Assert.Equal(18.0686m, stored.Longitude);
        Assert.Equal(ReceiptLocationSource.DeviceGps, stored.LocationSource);
        Assert.Equal(Noon.AddSeconds(1), stored.LocationCapturedAtUtc);
    }

    [RequiresSqlServerFact]
    public async Task A_receipt_with_no_coordinate_stores_no_location()
    {
        var owner = await SeedUserAsync().ConfigureAwait(true);

        var receipt = Receipt.Upload(ReceiptId.New(), owner, Noon);

        await using (var context = _database.CreateContext())
        {
            context.Receipts.Add(receipt);

            await context.SaveChangesAsync().ConfigureAwait(true);
        }

        await using var reader = _database.CreateContext();

        var stored = await reader.Receipts
            .AsNoTracking()
            .SingleAsync(r => r.Id == receipt.Id)
            .ConfigureAwait(true);

        Assert.Null(stored.Latitude);
        Assert.Null(stored.Longitude);
        Assert.Null(stored.LocationSource);
        Assert.Null(stored.LocationCapturedAtUtc);
    }

    [RequiresSqlServerFact]
    public async Task Clearing_forgets_only_the_caller_s_located_receipts()
    {
        var owner = await SeedUserAsync().ConfigureAwait(true);
        var stranger = await SeedUserAsync().ConfigureAwait(true);

        var located = Located(owner);
        var alsoLocated = Located(owner);
        var bare = Receipt.Upload(ReceiptId.New(), owner, Noon);
        var strangersLocated = Located(stranger);

        await using (var context = _database.CreateContext())
        {
            context.Receipts.AddRange(located, alsoLocated, bare, strangersLocated);

            await context.SaveChangesAsync().ConfigureAwait(true);
        }

        await using (var context = _database.CreateContext())
        {
            var repository = new SqlReceiptRepository(context);

            var mine = await repository.FindWithLocationAsync(owner).ConfigureAwait(true);

            Assert.Equal(2, mine.Count);
            Assert.All(mine, receipt => Assert.True(receipt.ClearLocation(Noon.AddDays(30))));

            await context.SaveChangesAsync().ConfigureAwait(true);
        }

        await using var reader = _database.CreateContext();

        var storedMine = await reader.Receipts
            .AsNoTracking()
            .Where(r => r.UserId == owner)
            .ToListAsync()
            .ConfigureAwait(true);

        Assert.All(storedMine, receipt =>
        {
            Assert.Null(receipt.Latitude);
            Assert.Null(receipt.Longitude);
            Assert.Null(receipt.LocationSource);
            Assert.Null(receipt.LocationCapturedAtUtc);
        });

        var storedStranger = await reader.Receipts
            .AsNoTracking()
            .SingleAsync(r => r.Id == strangersLocated.Id)
            .ConfigureAwait(true);

        Assert.Equal(59.3293m, storedStranger.Latitude);
        Assert.Equal(ReceiptLocationSource.DeviceGps, storedStranger.LocationSource);
    }

    private static Receipt Located(Guid owner)
    {
        var receipt = Receipt.Upload(ReceiptId.New(), owner, Noon);

        receipt.RecordDeviceLocation(59.3293m, 18.0686m, Noon.AddSeconds(1));

        return receipt;
    }

    private async Task<Guid> SeedUserAsync()
    {
        var id = Guid.NewGuid();
        var address = $"gps-{id:N}@kvitton.test";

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
