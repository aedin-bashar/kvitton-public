using Kvitton.Application.Receipts;
using Kvitton.Application.Retention;
using Kvitton.Domain.Quotas;
using Kvitton.Domain.Receipts;
using Kvitton.Domain.Warranties;
using Kvitton.Infrastructure.Identity;
using Kvitton.Infrastructure.Persistence;
using Kvitton.Infrastructure.Persistence.Entities;
using Kvitton.Infrastructure.Tests.Database;
using Microsoft.EntityFrameworkCore;

namespace Kvitton.Infrastructure.Tests.Persistence;

[Collection(SqlServerCollection.Name)]
public class SqlExpiredDataCleanerTests
{
    private static readonly DateTimeOffset Now = new(2026, 9, 6, 3, 0, 0, TimeSpan.Zero);

    private static readonly DateTimeOffset ReceiptCutOff = Now.AddDays(-Receipt.RetentionWindowDays);

    private readonly SqlServerDatabase _database;

    public SqlExpiredDataCleanerTests(SqlServerDatabase database) => _database = database;

    [RequiresSqlServerFact]
    public async Task Old_security_activity_is_purged_without_removing_recent_events()
    {
        var userId = await SeedUserAsync();
        await using var context = _database.CreateContext();
        context.SecurityEvents.AddRange(
            new SecurityEvent { UserId = userId, Kind = "login", AtUtc = Now.AddDays(-181) },
            new SecurityEvent { UserId = userId, Kind = "failed", AtUtc = Now });
        await context.SaveChangesAsync();

        await PurgeAsync();

        var remaining = await context.SecurityEvents.SingleAsync(e => e.UserId == userId);
        Assert.Equal("failed", remaining.Kind);
    }

    [RequiresSqlServerFact]
    public async Task A_receipt_soft_deleted_before_the_cut_off_is_hard_deleted()
    {
        var userId = await SeedUserAsync().ConfigureAwait(true);

        var doomed = await SeedReceiptAsync(userId, softDeletedAt: Now.AddDays(-40)).ConfigureAwait(true);
        var recent = await SeedReceiptAsync(userId, softDeletedAt: Now.AddDays(-10)).ConfigureAwait(true);
        var live = await SeedReceiptAsync(userId, softDeletedAt: null).ConfigureAwait(true);

        var purge = await PurgeAsync().ConfigureAwait(true);

        Assert.Equal(1, purge.ReceiptsErased);

        await using var context = _database.CreateContext();

        Assert.False(await Exists(context, doomed).ConfigureAwait(true));
        Assert.True(await Exists(context, recent).ConfigureAwait(true));
        Assert.True(await Exists(context, live).ConfigureAwait(true));
    }

    [RequiresSqlServerFact]
    public async Task The_cascade_takes_the_receipts_child_rows()
    {
        var userId = await SeedUserAsync().ConfigureAwait(true);

        var doomed = await SeedReceiptAsync(
            userId,
            softDeletedAt: Now.AddDays(-40),
            withChildRows: true).ConfigureAwait(true);

        await PurgeAsync().ConfigureAwait(true);

        await using var context = _database.CreateContext();

        Assert.Empty(await context.Set<ReceiptImage>().AsNoTracking()
            .Where(image => image.ReceiptId == doomed).ToListAsync().ConfigureAwait(true));
        Assert.Empty(await context.Set<ReceiptItem>().AsNoTracking()
            .Where(item => item.ReceiptId == doomed).ToListAsync().ConfigureAwait(true));
        Assert.Empty(await context.Set<ReceiptProcessingAttempt>().AsNoTracking()
            .Where(attempt => attempt.ReceiptId == doomed).ToListAsync().ConfigureAwait(true));
        Assert.Equal(
            0,
            await context.AnalysisQuotaReservations.CountAsync(r => r.ReceiptId == doomed).ConfigureAwait(true));
        Assert.Equal(
            0,
            await context.WarrantyTrackings.CountAsync(w => w.ReceiptId == doomed).ConfigureAwait(true));

        var vatRows = await context.Database
            .SqlQuery<int>(
                $"SELECT COUNT(*) AS [Value] FROM ReceiptVatDetails WHERE ReceiptId = {doomed.Value}")
            .SingleAsync()
            .ConfigureAwait(true);
        Assert.Equal(0, vatRows);
    }

    [RequiresSqlServerFact]
    public async Task A_duplicate_flag_from_a_live_receipt_to_a_doomed_one_does_not_block_the_delete()
    {
        var userId = await SeedUserAsync().ConfigureAwait(true);

        var doomed = await SeedReceiptAsync(userId, softDeletedAt: Now.AddDays(-40)).ConfigureAwait(true);
        var live = await SeedReceiptAsync(userId, softDeletedAt: null).ConfigureAwait(true);

        await using (var seed = _database.CreateContext())
        {
            seed.Set<ReceiptDuplicateFlag>().Add(new ReceiptDuplicateFlag
            {
                ReceiptId = live,
                MatchedReceiptId = doomed,
                MatchKind = DuplicateMatchKind.Fuzzy,
                Score = 0.9m,
                DetectedAtUtc = Now,
                Resolution = DuplicateResolution.Pending,
            });
            await seed.SaveChangesAsync().ConfigureAwait(true);
        }

        var purge = await PurgeAsync().ConfigureAwait(true);

        Assert.Equal(1, purge.ReceiptsErased);

        await using var context = _database.CreateContext();

        Assert.False(await Exists(context, doomed).ConfigureAwait(true));
        Assert.True(await Exists(context, live).ConfigureAwait(true));
        Assert.Empty(await context.Set<ReceiptDuplicateFlag>().AsNoTracking()
            .Where(flag => flag.MatchedReceiptId == doomed || flag.ReceiptId == doomed)
            .ToListAsync().ConfigureAwait(true));
    }

    [RequiresSqlServerFact]
    public async Task Only_refresh_tokens_expired_more_than_a_week_ago_are_pruned()
    {
        var userId = await SeedUserAsync().ConfigureAwait(true);

        var stale = await SeedTokenAsync(userId, expiresAt: Now.AddDays(-10)).ConfigureAwait(true);
        var lapsed = await SeedTokenAsync(userId, expiresAt: Now.AddDays(-2)).ConfigureAwait(true);
        var liveToken = await SeedTokenAsync(userId, expiresAt: Now.AddDays(20)).ConfigureAwait(true);

        var purge = await PurgeAsync().ConfigureAwait(true);

        Assert.Equal(1, purge.RefreshTokensErased);

        await using var context = _database.CreateContext();

        Assert.False(await context.RefreshTokens.AnyAsync(t => t.Id == stale).ConfigureAwait(true));
        Assert.True(await context.RefreshTokens.AnyAsync(t => t.Id == lapsed).ConfigureAwait(true));
        Assert.True(await context.RefreshTokens.AnyAsync(t => t.Id == liveToken).ConfigureAwait(true));
    }

    [RequiresSqlServerFact]
    public async Task Another_accounts_data_is_left_untouched()
    {
        var mine = await SeedUserAsync().ConfigureAwait(true);
        var theirs = await SeedUserAsync().ConfigureAwait(true);

        await SeedReceiptAsync(mine, softDeletedAt: Now.AddDays(-40)).ConfigureAwait(true);
        var theirDoomedLooking = await SeedReceiptAsync(theirs, softDeletedAt: null).ConfigureAwait(true);
        var theirStaleToken = await SeedTokenAsync(theirs, expiresAt: Now.AddDays(5)).ConfigureAwait(true);

        await PurgeAsync().ConfigureAwait(true);

        await using var context = _database.CreateContext();

        Assert.True(await Exists(context, theirDoomedLooking).ConfigureAwait(true));
        Assert.True(await context.RefreshTokens.AnyAsync(t => t.Id == theirStaleToken).ConfigureAwait(true));
    }

    private async Task<ExpiredDataPurge> PurgeAsync()
    {
        await using var context = _database.CreateContext();

        return await new SqlExpiredDataCleaner(context)
            .PurgeAsync(Now, ReceiptCutOff)
            .ConfigureAwait(true);
    }

    private static async Task<bool> Exists(KvittonDbContext context, ReceiptId id) =>
        await context.Receipts.IgnoreQueryFilters().AnyAsync(r => r.Id == id).ConfigureAwait(true);

    private async Task<Guid> SeedUserAsync()
    {
        var userId = Guid.NewGuid();
        var address = $"purge-{userId:N}@kvitton.test";

        await using var context = _database.CreateContext();

        context.Users.Add(new ApplicationUser(address)
        {
            Id = userId,
            Email = address,
            NormalizedUserName = address.ToUpperInvariant(),
            NormalizedEmail = address.ToUpperInvariant(),
            EmailConfirmed = true,
            SecurityStamp = Guid.NewGuid().ToString("N"),
        });

        await context.SaveChangesAsync().ConfigureAwait(false);

        return userId;
    }

    private async Task<ReceiptId> SeedReceiptAsync(
        Guid userId,
        DateTimeOffset? softDeletedAt,
        bool withChildRows = false)
    {
        var receipt = Receipt.Upload(ReceiptId.New(), userId, Now);
        receipt.Queue(Now);
        receipt.BeginProcessing(Now);

        if (withChildRows)
        {
            receipt.RecordExtraction(
                new ReceiptReading
                {
                    Merchant = ExtractedField<MerchantName>.Extracted(
                        MerchantName.From("Prylshopen"), 0.97m, "Prylshopen"),
                    TransactionDate = ExtractedField<DateOnly>.Extracted(new DateOnly(2026, 7, 1), 0.98m),
                    Subtotal = ExtractedField<Money>.Extracted(Money.From(80.00m, "SEK"), 0.98m),
                    TotalTax = ExtractedField<Money>.Extracted(Money.From(20.00m, "SEK"), 0.96m),
                    Total = ExtractedField<Money>.Extracted(Money.From(100.00m, "SEK"), 0.98m),
                    VatBreakdown = [VatBreakdown.From(25.00m, 20.00m, 0.95m)],
                    Items =
                    [
                        new ReceiptItemReading(ReceiptItemValues.From("Router", 1m, null, 100.00m), 0.9m),
                    ],
                },
                Now);
            receipt.CompleteExtraction(Now);
        }

        await using var context = _database.CreateContext();

        context.Receipts.Add(receipt);
        await context.SaveChangesAsync().ConfigureAwait(false);

        if (withChildRows)
        {
            context.Set<ReceiptImage>().Add(new ReceiptImage
            {
                ReceiptId = receipt.Id,
                Content = [1, 2, 3, 4],
                ContentType = "image/jpeg",
                FileSizeBytes = 4,
                FileHash = FileHash.Compute([1, 2, 3, 4]),
                UploadedAtUtc = Now,
            });

            new SqlReceiptProcessingAttemptStore(context).Add(NewProcessingAttempt.Ended(
                receipt.Id, attemptNumber: 1, ProcessingAttemptOutcome.Succeeded, Now, Now.AddSeconds(2)));

            context.AnalysisQuotaReservations.Add(
                AnalysisQuotaReservation.Reserve(Guid.NewGuid(), receipt.Id, userId, "2026-07", 1, Now));

            context.WarrantyTrackings.Add(WarrantyTracking.Create(
                WarrantyTrackingId.New(),
                userId,
                receipt.Id,
                null,
                "Router",
                24,
                new DateOnly(2026, 7, 1),
                note: null));

            await context.SaveChangesAsync().ConfigureAwait(false);
        }

        if (softDeletedAt is not null)
        {
            context.Entry(receipt).Property<DateTimeOffset?>("DeletedAtUtc").CurrentValue = softDeletedAt;
            await context.SaveChangesAsync().ConfigureAwait(false);
        }

        return receipt.Id;
    }

    private async Task<Guid> SeedTokenAsync(Guid userId, DateTimeOffset expiresAt)
    {
        var id = Guid.NewGuid();

        var hash = new byte[32];
        Guid.NewGuid().ToByteArray().CopyTo(hash, 0);
        Guid.NewGuid().ToByteArray().CopyTo(hash, 16);

        await using var context = _database.CreateContext();

        context.RefreshTokens.Add(new RefreshToken
        {
            Id = id,
            UserId = userId,
            TokenHash = hash,
            ExpiresAtUtc = expiresAt,
            CreatedAtUtc = expiresAt.AddDays(-30),
            CreatedByIp = "203.0.113.7",
            IsPersistent = true,
        });

        await context.SaveChangesAsync().ConfigureAwait(false);

        return id;
    }
}
