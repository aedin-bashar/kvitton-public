using System.Globalization;
using Kvitton.Application;
using Kvitton.Application.Categories;
using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Geocoding;
using Kvitton.Application.Merchants;
using Kvitton.Application.Quotas;
using Kvitton.Application.ReceiptAnalysis;
using Kvitton.Application.Receipts;
using Kvitton.Domain.Categories;
using Kvitton.Domain.Merchants;
using Kvitton.Domain.Quotas;
using Kvitton.Domain.Receipts;
using Kvitton.Infrastructure.BackgroundProcessing;
using Kvitton.Infrastructure.Identity;
using Kvitton.Infrastructure.Persistence;
using Kvitton.Infrastructure.Persistence.Entities;
using Kvitton.Infrastructure.Quotas;
using Kvitton.Infrastructure.Tests.Database;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Kvitton.Infrastructure.Tests.Pipeline;

internal sealed class PipelineWorld : IAsyncDisposable
{
    public static readonly TimeSpan StuckAfter = TimeSpan.FromMinutes(15);

    private readonly string _connectionString;
    private readonly ServiceProvider _provider;

    private PipelineWorld(
        string connectionString,
        DateTimeOffset start,
        int monthlyPageLimit,
        int defaultUserMonthlyPages)
    {
        _connectionString = connectionString;

        Clock = new MovableClock(start);

        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                [$"ConnectionStrings:{KvittonDbContext.ConnectionStringName}"] = connectionString,
                [$"{ReceiptAnalysisQuotaOptions.SectionName}:MonthlyPageLimit"] =
                    monthlyPageLimit.ToString(CultureInfo.InvariantCulture),
                [$"{ReceiptAnalysisQuotaOptions.SectionName}:DefaultUserMonthlyPages"] =
                    defaultUserMonthlyPages.ToString(CultureInfo.InvariantCulture),
            })
            .Build();

        var services = new ServiceCollection();

        services.AddLogging();

        services.AddKvittonApplication();
        services.AddKvittonPersistence(configuration);
        services.AddKvittonQuotas(configuration);
        services.AddKvittonBackgroundProcessing(configuration);

        services.AddSingleton<IClock>(Clock);
        services.AddSingleton<IReceiptAnalyzer>(Analyzer);

        services.AddSingleton<IGeocoder>(Geocoder);

        _provider = services.BuildServiceProvider(validateScopes: true);
    }

    public static async Task<PipelineWorld> CreateAsync(
        SqlServerDatabase database,
        int monthlyPageLimit,
        int defaultUserMonthlyPages,
        DateTimeOffset? start = null)
    {
        ArgumentNullException.ThrowIfNull(database);

        return new PipelineWorld(
            await database.CreateDatabaseAsync().ConfigureAwait(false),
            start ?? InAMonthOfItsOwn(),
            monthlyPageLimit,
            defaultUserMonthlyPages);
    }

    public async ValueTask DisposeAsync()
    {
        await _provider.DisposeAsync().ConfigureAwait(false);
        await SqlServerDatabase.DropAsync(_connectionString).ConfigureAwait(false);
    }

    public MovableClock Clock { get; }

    public ScriptedAnalyzer Analyzer { get; } = new();

    public ReceiptProcessingWorker CreateProcessingWorker() =>
        ActivatorUtilities.CreateInstance<ReceiptProcessingWorker>(_provider);

    public ScriptedGeocoder Geocoder { get; } = new();

    public IQuotaPeriodCalculator Calendar => _provider.GetRequiredService<IQuotaPeriodCalculator>();

    public string PeriodKey => Calendar.PeriodKeyAt(Clock.UtcNow);

    public static DateTimeOffset InAMonthOfItsOwn() =>
        new(2045, 6, 15, 12, 0, 0, TimeSpan.Zero);

    public async Task<Guid> NewUserAsync()
    {
        var id = Guid.NewGuid();
        var address = $"pipeline-{id:N}@kvitton.test";

        await using var context = SqlServerDatabase.CreateContext(_connectionString);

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

    public async Task<ReceiptId> UploadAsync(
        Guid userId,
        bool withImage = true,
        (decimal Latitude, decimal Longitude)? deviceLocation = null)
    {
        var now = Clock.UtcNow;
        var receipt = Receipt.Upload(ReceiptId.New(), userId, now);

        if (deviceLocation is { } where)
        {
            receipt.RecordDeviceLocation(where.Latitude, where.Longitude, now);
        }

        receipt.Queue(now);

        await using var scope = _provider.CreateAsyncScope();

        scope.ServiceProvider.GetRequiredService<IReceiptRepository>().Add(receipt);

        if (withImage)
        {
            scope.ServiceProvider.GetRequiredService<IReceiptImageStore>().Add(new NewReceiptImage(
                receipt.Id,
                Guid.NewGuid().ToByteArray(),
                "image/jpeg",
                "kvitto.jpg",
                Width: 1024,
                Height: 1536,
                Thumbnail: null,
                now));
        }

        await scope.ServiceProvider
            .GetRequiredService<IUnitOfWork>()
            .SaveChangesAsync()
            .ConfigureAwait(true);

        return receipt.Id;
    }

    public async Task<ReceiptProcessingResult> ProcessAsync(ReceiptId id, Guid userId)
    {
        await using var scope = _provider.CreateAsyncScope();

        var result = await scope.ServiceProvider
            .GetRequiredService<IDispatcher>()
            .SendAsync(new ProcessReceipt(userId, id), CancellationToken.None)
            .ConfigureAwait(true);

        Assert.True(result.IsSuccess, $"Processing {id} failed with {result}.");

        return result.Value;
    }

    public async Task<Result> CorrectAsync(ReceiptId id, Guid userId, ReceiptCorrections corrections)
    {
        await using var scope = _provider.CreateAsyncScope();

        return await scope.ServiceProvider
            .GetRequiredService<IDispatcher>()
            .SendAsync(new UpdateReceiptData(userId, id, corrections), CancellationToken.None)
            .ConfigureAwait(true);
    }

    public async Task<Result<CategoryCorrectionOutcome>> CorrectCategoryAsync(
        ReceiptId id,
        Guid userId,
        CategoryId categoryId)
    {
        await using var scope = _provider.CreateAsyncScope();

        return await scope.ServiceProvider
            .GetRequiredService<IDispatcher>()
            .SendAsync(new CorrectReceiptCategory(userId, id, categoryId), CancellationToken.None)
            .ConfigureAwait(true);
    }

    public async Task<ClearedReceiptLocations> ClearLocationsAsync(Guid userId)
    {
        await using var scope = _provider.CreateAsyncScope();

        var result = await scope.ServiceProvider
            .GetRequiredService<IDispatcher>()
            .SendAsync(new ClearReceiptLocations(userId), CancellationToken.None)
            .ConfigureAwait(true);

        Assert.True(result.IsSuccess, $"Clearing locations failed with {result}.");

        return result.Value;
    }

    public async Task<GeocodedMerchants> GeocodeAsync()
    {
        await using var scope = _provider.CreateAsyncScope();

        var result = await scope.ServiceProvider
            .GetRequiredService<IDispatcher>()
            .SendAsync(new GeocodePendingMerchants(), CancellationToken.None)
            .ConfigureAwait(true);

        Assert.True(result.IsSuccess, $"The geocoding pass failed with {result}.");

        return result.Value;
    }

    public async Task<IReadOnlyList<Merchant>> PendingGeocodingAsync(int batchSize = 20)
    {
        await using var scope = _provider.CreateAsyncScope();

        return await scope.ServiceProvider
            .GetRequiredService<IMerchantRepository>()
            .FindPendingGeocodingAsync(batchSize)
            .ConfigureAwait(true);
    }

    public async Task<CategoryId> CategoryIdForKeyAsync(string key)
    {
        await using var context = SqlServerDatabase.CreateContext(_connectionString);

        return await context.Categories
            .AsNoTracking()
            .Where(category => category.Key == key)
            .Select(category => category.Id)
            .SingleAsync()
            .ConfigureAwait(true);
    }

    public async Task<IReadOnlyList<CategoryRule>> LearnedRulesAsync(Guid userId)
    {
        await using var context = SqlServerDatabase.CreateContext(_connectionString);

        return await context.CategoryRules
            .AsNoTracking()
            .Where(rule => rule.Scope == CategoryRuleScope.User && rule.UserId == userId)
            .ToListAsync()
            .ConfigureAwait(true);
    }

    public async Task<CategoryRule> SystemRuleAsync(string pattern)
    {
        await using var context = SqlServerDatabase.CreateContext(_connectionString);

        return await context.CategoryRules
            .AsNoTracking()
            .SingleAsync(
                rule => rule.Scope == CategoryRuleScope.System && rule.Pattern == pattern)
            .ConfigureAwait(true);
    }

    public async Task<Merchant> MerchantAsync(MerchantId id)
    {
        await using var context = SqlServerDatabase.CreateContext(_connectionString);

        return await context.Merchants
            .AsNoTracking()
            .SingleAsync(merchant => merchant.Id == id)
            .ConfigureAwait(true);
    }

    public async Task<Receipt> LoadAsync(ReceiptId id, Guid userId)
    {
        await using var scope = _provider.CreateAsyncScope();

        var receipt = await scope.ServiceProvider
            .GetRequiredService<IReceiptRepository>()
            .FindAsync(id, userId)
            .ConfigureAwait(true);

        Assert.NotNull(receipt);

        return receipt;
    }

    public async Task<IReadOnlyList<DuplicateFlag>> DuplicateFlagsAsync(ReceiptId id)
    {
        await using var scope = _provider.CreateAsyncScope();

        return await scope.ServiceProvider
            .GetRequiredService<IReceiptDuplicateFlagStore>()
            .ListAsync(id)
            .ConfigureAwait(true);
    }

    public async Task<Pass?> ProcessNextAsync()
    {
        QueuedReceipt? next;

        await using (var scope = _provider.CreateAsyncScope())
        {
            next = await scope.ServiceProvider
                .GetRequiredService<IReceiptRepository>()
                .FindNextQueuedAsync()
                .ConfigureAwait(true);
        }

        return next is null
            ? null
            : new Pass(next.Id, await ProcessAsync(next.Id, next.UserId).ConfigureAwait(true));
    }

    public async Task<IReadOnlyList<Pass>> DrainAsync(TimeSpan? tick = null, int limit = 32)
    {
        var passes = new List<Pass>();

        while (passes.Count < limit)
        {
            if (await ProcessNextAsync().ConfigureAwait(true) is not { } pass)
            {
                return passes;
            }

            passes.Add(pass);

            if (tick is { } by)
            {
                Clock.Advance(by);
            }
        }

        Assert.Fail(
            $"The queue was still handing out receipts after {limit} passes. A receipt that stays "
            + "Queued is being drained for ever.");

        return passes;
    }

    public async Task<int> RequeueAsync()
    {
        await using var scope = _provider.CreateAsyncScope();

        var result = await scope.ServiceProvider
            .GetRequiredService<IDispatcher>()
            .SendAsync(new RequeueWaitingReceipts(), CancellationToken.None)
            .ConfigureAwait(true);

        Assert.True(result.IsSuccess, $"The requeue pass failed with {result}.");

        return result.Value.Count;
    }

    public async Task<RecoveredStuckReceipts> RecoverAsync(TimeSpan? timeout = null)
    {
        await using var scope = _provider.CreateAsyncScope();

        var result = await scope.ServiceProvider
            .GetRequiredService<IDispatcher>()
            .SendAsync(new RecoverStuckReceipts(timeout ?? StuckAfter), CancellationToken.None)
            .ConfigureAwait(true);

        Assert.True(result.IsSuccess, $"The recovery pass failed with {result}.");

        return result.Value;
    }

    public async Task<QuotaPeriodRenewal> RenewAsync()
    {
        await using var scope = _provider.CreateAsyncScope();

        return await scope.ServiceProvider
            .GetRequiredService<IQuotaPeriodRenewalService>()
            .EnsureCurrentPeriodAsync(Clock.UtcNow)
            .ConfigureAwait(true);
    }

    public async Task<Guid> StrandAsync(ReceiptId id, Guid userId)
    {
        await using var scope = _provider.CreateAsyncScope();

        var reservation = await scope.ServiceProvider
            .GetRequiredService<IQuotaReservationService>()
            .ReserveAsync(id, userId, pages: 1, Clock.UtcNow)
            .ConfigureAwait(true);

        Assert.Equal(QuotaReservationOutcome.Reserved, reservation.Outcome);

        var receipt = await scope.ServiceProvider
            .GetRequiredService<IReceiptRepository>()
            .FindAsync(id, userId)
            .ConfigureAwait(true);

        Assert.NotNull(receipt);

        receipt.BeginProcessing(Clock.UtcNow);

        await scope.ServiceProvider
            .GetRequiredService<IUnitOfWork>()
            .SaveChangesAsync()
            .ConfigureAwait(true);

        return reservation.ReservationId;
    }

    public async Task SettleAsync(Guid reservationId, QuotaSettlement settlement)
    {
        await using var scope = _provider.CreateAsyncScope();

        Assert.True(
            await scope.ServiceProvider
                .GetRequiredService<IQuotaReservationService>()
                .SettleAsync(reservationId, settlement, Clock.UtcNow)
                .ConfigureAwait(true),
            $"Reservation {reservationId} was not outstanding, so nothing was settled.");
    }

    public async Task SetCapAsync(Guid userId, int? pages)
    {
        await using var context = SqlServerDatabase.CreateContext(_connectionString);

        var usage = await context.UserQuotaUsages
            .SingleAsync(u => u.UserId == userId && u.PeriodKey == PeriodKey)
            .ConfigureAwait(true);

        usage.OverrideCap(pages, Clock.UtcNow);

        await context.SaveChangesAsync().ConfigureAwait(true);
    }

    public async Task<Receipt> ReceiptAsync(ReceiptId id)
    {
        await using var context = SqlServerDatabase.CreateContext(_connectionString);

        return await context.Receipts.AsNoTracking().SingleAsync(r => r.Id == id).ConfigureAwait(true);
    }

    public async Task<Ledger> LedgerAsync(Guid userId, string? periodKey = null)
    {
        var key = periodKey ?? PeriodKey;

        await using var context = SqlServerDatabase.CreateContext(_connectionString);

        var period = await context.AnalysisQuotaPeriods
            .AsNoTracking()
            .SingleOrDefaultAsync(p => p.PeriodKey == key)
            .ConfigureAwait(true);

        var usage = await context.UserQuotaUsages
            .AsNoTracking()
            .SingleOrDefaultAsync(u => u.UserId == userId && u.PeriodKey == key)
            .ConfigureAwait(true);

        var reservations = await context.AnalysisQuotaReservations
            .AsNoTracking()
            .Where(r => r.UserId == userId && r.PeriodKey == key)
            .CountAsync()
            .ConfigureAwait(true);

        return new Ledger(period, usage, reservations);
    }

    public async Task<QuotaReservationStatus?> PageAsync(ReceiptId id)
    {
        await using var scope = _provider.CreateAsyncScope();

        var latest = await scope.ServiceProvider
            .GetRequiredService<IQuotaReservationService>()
            .FindLatestForReceiptAsync(id)
            .ConfigureAwait(true);

        return latest?.Status;
    }

    public async Task<IReadOnlyList<ReceiptProcessingAttempt>> AttemptsAsync(ReceiptId id)
    {
        await using var context = SqlServerDatabase.CreateContext(_connectionString);

        return await context.Set<ReceiptProcessingAttempt>()
            .AsNoTracking()
            .Where(attempt => attempt.ReceiptId == id)
            .OrderBy(attempt => attempt.AttemptNumber)
            .ToListAsync()
            .ConfigureAwait(true);
    }

    public sealed record Pass(ReceiptId Id, ReceiptProcessingResult Result);

    public sealed record Ledger(
        AnalysisQuotaPeriod? Period,
        UserQuotaUsage? Usage,
        int Reservations);
}

internal sealed class MovableClock : IClock
{
    public MovableClock(DateTimeOffset now) => UtcNow = now;

    public DateTimeOffset UtcNow { get; private set; }

    public void Advance(TimeSpan by)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(by, TimeSpan.Zero);

        UtcNow += by;
    }

    public void MoveTo(DateTimeOffset instant)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(instant, UtcNow);

        UtcNow = instant;
    }
}

internal sealed class ScriptedAnalyzer : IReceiptAnalyzer
{
    public Func<CancellationToken, Task<ReceiptAnalysisResult>>? PendingResponse { get; set; }

    private readonly Dictionary<ReceiptId, Func<ReceiptAnalysisResult>> _scripted = [];

    public Func<ReceiptAnalysisResult> Default { get; set; } =
        () => ReceiptAnalysisResult.Succeeded(new ExtractedReceipt());

    public List<ReceiptId> Asked { get; } = [];

    public void Answer(ReceiptId id, ReceiptAnalysisResult result) => _scripted[id] = () => result;

    public void Throw(ReceiptId id) =>
        _scripted[id] = () => throw new InvalidOperationException("the provider adapter is broken");

    public Task<ReceiptAnalysisResult> AnalyzeAsync(
        ReceiptAnalysisRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        Asked.Add(request.ReceiptId);

        if (PendingResponse is not null)
        {
            return PendingResponse(cancellationToken);
        }

        return Task.FromResult(
            _scripted.TryGetValue(request.ReceiptId, out var scripted)
                ? scripted()
                : Default());
    }
}

internal sealed class ScriptedGeocoder : IGeocoder
{
    public List<GeocodeQuery> Requests { get; } = [];

    public Func<GeocodeQuery, GeocodeResult> Answer { get; set; } =
        _ => GeocodeResult.Success(59.3326m, 18.0649m);

    public Task<GeocodeResult> GeocodeAsync(
        GeocodeQuery query,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        Requests.Add(query);

        return Task.FromResult(Answer(query));
    }
}
