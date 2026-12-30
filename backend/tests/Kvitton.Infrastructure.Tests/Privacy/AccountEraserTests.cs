using Kvitton.Application.Privacy;
using Kvitton.Application.Receipts;
using Kvitton.Domain.Budgets;
using Kvitton.Domain.Categories;
using Kvitton.Domain.Quotas;
using Kvitton.Domain.Receipts;
using Kvitton.Domain.Warranties;
using Kvitton.Infrastructure.Identity;
using Kvitton.Infrastructure.Persistence;
using Kvitton.Infrastructure.Persistence.Entities;
using Kvitton.Infrastructure.Tests.Database;
using Kvitton.Infrastructure.Time;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Kvitton.Infrastructure.Tests.Privacy;

[Collection(SqlServerCollection.Name)]
public class AccountEraserTests
{
    private static readonly DateTimeOffset Now = new(2026, 9, 1, 9, 0, 0, TimeSpan.Zero);

    private readonly SqlServerDatabase _database;

    public AccountEraserTests(SqlServerDatabase database) => _database = database;

    [RequiresSqlServerFact]
    public async Task Erasing_an_account_removes_it_and_everything_belonging_to_it()
    {
        var (userId, receiptIds) = await SeedAccountAsync().ConfigureAwait(true);

        await using var provider = BuildContainer();
        using var scope = provider.CreateScope();

        var outcome = await scope.ServiceProvider
            .GetRequiredService<IAccountEraser>()
            .EraseAsync(userId)
            .ConfigureAwait(true);

        Assert.NotNull(outcome);

        Assert.Equal(2, outcome!.ReceiptsErased);
        Assert.Equal(1, outcome.ImagesErased);
        Assert.Equal($"erasme-{userId:N}@kvitton.test", outcome.Email);

        await using var context = _database.CreateContext();

        Assert.False(await context.Users.AnyAsync(u => u.Id == userId).ConfigureAwait(true));
        Assert.Equal(0, await context.UserProfiles.CountAsync(p => p.UserId == userId).ConfigureAwait(true));
        Assert.Equal(
            0,
            await context.Receipts
                .IgnoreQueryFilters()
                .CountAsync(r => r.UserId == userId)
                .ConfigureAwait(true));
        Assert.Equal(0, await context.Budgets.CountAsync(b => b.UserId == userId).ConfigureAwait(true));
        Assert.Equal(
            0,
            await context.WarrantyTrackings.CountAsync(w => w.UserId == userId).ConfigureAwait(true));
        Assert.Equal(
            0,
            await context.Categories.CountAsync(c => c.UserId == userId).ConfigureAwait(true));
        Assert.Equal(
            0,
            await context.CategoryRules.CountAsync(r => r.UserId == userId).ConfigureAwait(true));
        Assert.Equal(
            0,
            await context.UserQuotaUsages.CountAsync(u => u.UserId == userId).ConfigureAwait(true));
        Assert.Equal(
            0,
            await context.AnalysisQuotaReservations.CountAsync(r => r.UserId == userId).ConfigureAwait(true));
        Assert.Equal(
            0,
            await context.RefreshTokens.CountAsync(token => token.UserId == userId).ConfigureAwait(true));

        var images = await context.Set<ReceiptImage>().AsNoTracking().ToListAsync().ConfigureAwait(true);
        Assert.DoesNotContain(images, image => receiptIds.Contains(image.ReceiptId.Value));

        var flags = await context.Set<ReceiptDuplicateFlag>().AsNoTracking().ToListAsync().ConfigureAwait(true);
        Assert.DoesNotContain(
            flags,
            flag => receiptIds.Contains(flag.ReceiptId.Value)
                || receiptIds.Contains(flag.MatchedReceiptId.Value));

        var items = await context.Set<ReceiptItem>().AsNoTracking().ToListAsync().ConfigureAwait(true);
        Assert.DoesNotContain(items, item => receiptIds.Contains(item.ReceiptId.Value));

        var attempts = await context.Set<ReceiptProcessingAttempt>()
            .AsNoTracking()
            .ToListAsync()
            .ConfigureAwait(true);
        Assert.DoesNotContain(attempts, attempt => receiptIds.Contains(attempt.ReceiptId.Value));

        var ids = receiptIds.ToArray();
        var vatRows = await context.Database
            .SqlQuery<int>(
                $"SELECT COUNT(*) AS [Value] FROM ReceiptVatDetails WHERE ReceiptId IN ({ids[0]}, {ids[1]})")
            .SingleAsync()
            .ConfigureAwait(true);
        Assert.Equal(0, vatRows);
    }

    [RequiresSqlServerFact]
    public async Task Another_account_is_left_untouched()
    {
        var (mine, _) = await SeedAccountAsync().ConfigureAwait(true);
        var (theirs, theirReceipts) = await SeedAccountAsync().ConfigureAwait(true);

        await using var provider = BuildContainer();
        using var scope = provider.CreateScope();

        await scope.ServiceProvider
            .GetRequiredService<IAccountEraser>()
            .EraseAsync(mine)
            .ConfigureAwait(true);

        await using var context = _database.CreateContext();

        Assert.True(await context.Users.AnyAsync(u => u.Id == theirs).ConfigureAwait(true));
        Assert.Equal(
            2,
            await context.Receipts
                .IgnoreQueryFilters()
                .CountAsync(r => r.UserId == theirs)
                .ConfigureAwait(true));
        Assert.Equal(1, await context.Budgets.CountAsync(b => b.UserId == theirs).ConfigureAwait(true));

        var images = await context.Set<ReceiptImage>().AsNoTracking().ToListAsync().ConfigureAwait(true);
        Assert.Contains(images, image => theirReceipts.Contains(image.ReceiptId.Value));

        Assert.True(await context.CategoryRules.AnyAsync(r => r.UserId == null).ConfigureAwait(true));
    }

    [RequiresSqlServerFact]
    public async Task An_unknown_account_reports_nothing()
    {
        await using var provider = BuildContainer();
        using var scope = provider.CreateScope();

        var outcome = await scope.ServiceProvider
            .GetRequiredService<IAccountEraser>()
            .EraseAsync(Guid.NewGuid())
            .ConfigureAwait(true);

        Assert.Null(outcome);
    }

    private async Task<(Guid UserId, IReadOnlyList<Guid> ReceiptIds)> SeedAccountAsync()
    {
        var userId = Guid.NewGuid();
        var address = $"erasme-{userId:N}@kvitton.test";

        var live = Receipt.Upload(ReceiptId.New(), userId, Now);
        live.Queue(Now);
        live.BeginProcessing(Now);

        live.RecordExtraction(
            new ReceiptReading
            {
                Merchant = ExtractedField<MerchantName>.Extracted(
                    MerchantName.From("Prylshopen"), 0.97m, "Prylshopen"),
                TransactionDate = ExtractedField<DateOnly>.Extracted(new DateOnly(2026, 8, 1), 0.98m),
                Subtotal = ExtractedField<Money>.Extracted(Money.From(80.00m, "SEK"), 0.98m),
                TotalTax = ExtractedField<Money>.Extracted(Money.From(20.00m, "SEK"), 0.96m),
                Total = ExtractedField<Money>.Extracted(Money.From(100.00m, "SEK"), 0.98m),
                VatBreakdown = [VatBreakdown.From(25.00m, 20.00m, 0.95m)],
                Items =
                [
                    new ReceiptItemReading(
                        ReceiptItemValues.From("Router", 1m, null, 100.00m), 0.9m),
                ],
            },
            Now);
        live.CompleteExtraction(Now);

        var removed = Receipt.Upload(ReceiptId.New(), userId, Now);
        removed.Queue(Now);

        var personalCategory = Category.CreatePersonal(
            new CategoryId(Guid.NewGuid()),
            userId,
            "Prylar",
            "Gadgets",
            "tag",
            "#334455");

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

        context.UserProfiles.Add(new UserProfile
        {
            UserId = userId,
            DisplayName = string.Empty,
            LanguageCode = "sv",
            CurrencyCode = "SEK",
            CreatedAtUtc = Now,
            UpdatedAtUtc = Now,
        });

        removed.Delete(Now);

        context.Receipts.AddRange(live, removed);
        await context.SaveChangesAsync().ConfigureAwait(true);

        context.Set<ReceiptImage>().Add(new ReceiptImage
        {
            ReceiptId = live.Id,
            Content = [1, 2, 3, 4],
            ContentType = "image/jpeg",
            FileSizeBytes = 4,
            FileHash = FileHash.Compute([1, 2, 3, 4]),
            UploadedAtUtc = Now,
        });

        context.Set<ReceiptDuplicateFlag>().Add(new ReceiptDuplicateFlag
        {
            ReceiptId = removed.Id,
            MatchedReceiptId = live.Id,
            MatchKind = DuplicateMatchKind.ExactHash,
            Score = 1m,
            DetectedAtUtc = Now,
            Resolution = DuplicateResolution.Pending,
        });

        new SqlReceiptProcessingAttemptStore(context).Add(NewProcessingAttempt.Ended(
            live.Id, attemptNumber: 1, ProcessingAttemptOutcome.Succeeded, Now, Now.AddSeconds(2)));

        context.AnalysisQuotaReservations.Add(
            AnalysisQuotaReservation.Reserve(Guid.NewGuid(), live.Id, userId, "2026-09", 1, Now));

        context.UserQuotaUsages.Add(
            UserQuotaUsage.Open(Guid.NewGuid(), userId, "2026-09", Now));

        context.Budgets.Add(Budget.Create(
            BudgetId.New(),
            userId,
            categoryId: null,
            BudgetPeriodType.Monthly,
            Money.From(3000m, "SEK"),
            new DateOnly(2026, 9, 1)));

        context.Categories.Add(personalCategory);
        context.CategoryRules.Add(CategoryRule.CreateUserRule(
            CategoryRuleId.New(),
            userId,
            personalCategory.Id,
            "prylshopen",
            Now));

        context.WarrantyTrackings.Add(WarrantyTracking.Create(
            WarrantyTrackingId.New(),
            userId,
            live.Id,
            null,
            "Router",
            24,
            new DateOnly(2026, 8, 1),
            note: null));

        var tokenHash = new byte[32];
        Guid.NewGuid().ToByteArray().CopyTo(tokenHash, 0);
        Guid.NewGuid().ToByteArray().CopyTo(tokenHash, 16);

        context.RefreshTokens.Add(new RefreshToken
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            TokenHash = tokenHash,
            ExpiresAtUtc = Now.AddDays(30),
            CreatedAtUtc = Now,
            CreatedByIp = "203.0.113.7",
            IsPersistent = true,
        });

        await context.SaveChangesAsync().ConfigureAwait(true);

        return (userId, new[] { live.Id.Value, removed.Id.Value });
    }

    private ServiceProvider BuildContainer()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Kvitton"] = _database.ConnectionString,
            })
            .Build();

        var services = new ServiceCollection();

        services.AddLogging();
        services.AddDataProtection();
        services.AddKvittonPersistence(configuration);
        services.AddKvittonTime();
        services.AddKvittonIdentity(configuration);

        return services.BuildServiceProvider(validateScopes: true);
    }
}
