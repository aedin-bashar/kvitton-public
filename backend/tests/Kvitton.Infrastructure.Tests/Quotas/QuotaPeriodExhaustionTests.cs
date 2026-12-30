using Kvitton.Application.Quotas;
using Kvitton.Domain.Quotas;
using Kvitton.Domain.Receipts;
using Kvitton.Infrastructure.Persistence;
using Kvitton.Infrastructure.Quotas;
using Kvitton.Infrastructure.Tests.Database;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Kvitton.Infrastructure.Tests.Quotas;

[Collection(SqlServerCollection.Name)]
public class QuotaPeriodExhaustionTests
{
    private static readonly Guid Owner = Guid.Parse("6f1f3c1e-0000-4000-8000-00000000e901");

    private readonly SqlServerDatabase _database;

    public QuotaPeriodExhaustionTests(SqlServerDatabase database)
    {
        _database = database;
    }

    [RequiresSqlServerFact]
    public async Task Closing_a_month_writes_the_flag_and_moves_no_counter()
    {
        var now = QuotaTestMonth.Next();
        var periodKey = await OpenAsync(now, completed: 40).ConfigureAwait(true);

        var closed = await CloseAsync(periodKey, now).ConfigureAwait(true);

        Assert.True(closed.WasFirstReport);
        Assert.Equal(periodKey, closed.PeriodKey);

        var period = await ReadAsync(periodKey).ConfigureAwait(true);

        Assert.True(period.ProviderReportedExhausted);
        Assert.Equal(now, period.ProviderExhaustedAtUtc);
        Assert.Equal(40, period.CompletedPages);
        Assert.Equal(500, period.LimitPages);
    }

    [RequiresSqlServerFact]
    public async Task A_closed_month_reports_nothing_available()
    {
        var now = QuotaTestMonth.Next();
        var periodKey = await OpenAsync(now, completed: 40).ConfigureAwait(true);

        await CloseAsync(periodKey, now).ConfigureAwait(true);

        Assert.Equal(0, (await ReadAsync(periodKey).ConfigureAwait(true)).AvailablePages);
    }

    [RequiresSqlServerFact]
    public async Task Closing_a_month_that_is_already_closed_changes_nothing()
    {
        var now = QuotaTestMonth.Next();
        var periodKey = await OpenAsync(now).ConfigureAwait(true);

        var first = await CloseAsync(periodKey, now).ConfigureAwait(true);
        var again = await CloseAsync(periodKey, now.AddHours(2)).ConfigureAwait(true);

        Assert.True(first.WasFirstReport);
        Assert.False(again.WasFirstReport);

        Assert.Equal(now, (await ReadAsync(periodKey).ConfigureAwait(true)).ProviderExhaustedAtUtc);
    }

    [RequiresSqlServerFact]
    public async Task Closing_a_month_that_has_no_row_throws()
    {
        var now = QuotaTestMonth.Next();
        var periodKey = new CalendarMonthQuotaPeriodCalculator().PeriodKeyAt(now);

        await Assert.ThrowsAsync<QuotaLedgerException>(() => CloseAsync(periodKey, now))
            .ConfigureAwait(true);
    }

    [Theory]
    [InlineData("")]
    [InlineData("2026-13")]
    [InlineData("2026-8")]
    public async Task A_key_that_is_not_a_month_is_refused(string periodKey)
    {
        var options = new DbContextOptionsBuilder<KvittonDbContext>().UseSqlServer().Options;

        await using var context = new KvittonDbContext(options);

        await Assert.ThrowsAsync<ArgumentException>(
                () => CreateService(context).RecordProviderExhaustionAsync(periodKey, QuotaTestMonth.Next()))
            .ConfigureAwait(true);
    }

    [RequiresSqlServerFact]
    public async Task A_closed_month_refuses_the_next_reservation_although_it_has_pages()
    {
        var now = QuotaTestMonth.Next();
        var periodKey = await OpenAsync(now, completed: 40).ConfigureAwait(true);

        await CloseAsync(periodKey, now).ConfigureAwait(true);

        await using var context = _database.CreateContext();

        var reservation = await new SqlQuotaReservationService(
                context,
                new CalendarMonthQuotaPeriodCalculator(),
                Options.Create(new ReceiptAnalysisQuotaOptions()),
                NullLogger<SqlQuotaReservationService>.Instance)
            .ReserveAsync(ReceiptId.New(), Owner, 1, now)
            .ConfigureAwait(true);

        Assert.Equal(QuotaReservationOutcome.GlobalQuotaExhausted, reservation.Outcome);

        Assert.Equal(periodKey, reservation.PeriodKey);
    }

    private async Task<string> OpenAsync(DateTimeOffset now, int completed = 0)
    {
        var periodKey = new CalendarMonthQuotaPeriodCalculator().PeriodKeyAt(now);

        await using var context = _database.CreateContext();

        var period = AnalysisQuotaPeriod.Open(Guid.NewGuid(), periodKey, 500, now);

        if (completed > 0)
        {
            period.TryReserve(completed, now);
            period.CompleteReservation(completed, now);
        }

        context.AnalysisQuotaPeriods.Add(period);

        await context.SaveChangesAsync().ConfigureAwait(true);

        return periodKey;
    }

    private async Task<QuotaPeriodExhaustion> CloseAsync(
        string periodKey,
        DateTimeOffset nowUtc)
    {
        await using var context = _database.CreateContext();

        return await CreateService(context)
            .RecordProviderExhaustionAsync(periodKey, nowUtc)
            .ConfigureAwait(false);
    }

    private async Task<AnalysisQuotaPeriod> ReadAsync(string periodKey)
    {
        await using var context = _database.CreateContext();

        return await context.AnalysisQuotaPeriods
            .AsNoTracking()
            .SingleAsync(period => period.PeriodKey == periodKey)
            .ConfigureAwait(true);
    }

    private static SqlQuotaPeriodExhaustionService CreateService(KvittonDbContext context) =>
        new(context, NullLogger<SqlQuotaPeriodExhaustionService>.Instance);
}
