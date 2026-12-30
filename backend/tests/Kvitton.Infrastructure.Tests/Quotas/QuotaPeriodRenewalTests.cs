using Kvitton.Application.Quotas;
using Kvitton.Domain.Quotas;
using Kvitton.Infrastructure.Persistence;
using Kvitton.Infrastructure.Quotas;
using Kvitton.Infrastructure.Tests.Database;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Kvitton.Infrastructure.Tests.Quotas;

[Collection(SqlServerCollection.Name)]
public class QuotaPeriodRenewalTests
{
    private readonly SqlServerDatabase _database;

    public QuotaPeriodRenewalTests(SqlServerDatabase database)
    {
        _database = database;
    }

    [RequiresSqlServerFact]
    public async Task A_month_that_has_no_row_is_opened()
    {
        var now = QuotaTestMonth.Next();

        var renewal = await EnsureAsync(now).ConfigureAwait(true);

        Assert.Equal(QuotaPeriodRenewalOutcome.Opened, renewal.Outcome);
        Assert.True(renewal.WasOpened);

        var period = await ReadAsync(renewal.PeriodKey).ConfigureAwait(true);

        Assert.Equal(500, period.LimitPages);
        Assert.Equal(0, period.ReservedPages);
        Assert.Equal(0, period.CompletedPages);
        Assert.False(period.ProviderReportedExhausted);
        Assert.Equal(500, period.AvailablePages);
    }

    [RequiresSqlServerFact]
    public async Task The_month_it_opens_is_the_one_the_calendar_names()
    {
        var now = QuotaTestMonth.Next();

        var renewal = await EnsureAsync(now).ConfigureAwait(true);

        Assert.Equal(new CalendarMonthQuotaPeriodCalculator().PeriodKeyAt(now), renewal.PeriodKey);
    }

    [RequiresSqlServerFact]
    public async Task A_month_that_is_already_open_is_left_alone()
    {
        var now = QuotaTestMonth.Next();

        var first = await EnsureAsync(now).ConfigureAwait(true);
        var again = await EnsureAsync(now.AddHours(3)).ConfigureAwait(true);

        Assert.Equal(QuotaPeriodRenewalOutcome.Opened, first.Outcome);
        Assert.Equal(QuotaPeriodRenewalOutcome.AlreadyOpen, again.Outcome);
        Assert.Equal(first.PeriodKey, again.PeriodKey);

        await using var context = _database.CreateContext();

        Assert.Equal(
            1,
            await context.AnalysisQuotaPeriods
                .CountAsync(period => period.PeriodKey == first.PeriodKey)
                .ConfigureAwait(true));
    }

    [RequiresSqlServerFact]
    public async Task A_month_that_has_been_spent_is_not_reopened()
    {
        var now = QuotaTestMonth.Next();

        var opened = await EnsureAsync(now).ConfigureAwait(true);

        await using (var seeding = _database.CreateContext())
        {
            var period = await seeding.AnalysisQuotaPeriods
                .SingleAsync(candidate => candidate.PeriodKey == opened.PeriodKey)
                .ConfigureAwait(true);

            period.TryReserve(4, now);
            period.CompleteReservation(4, now);

            await seeding.SaveChangesAsync().ConfigureAwait(true);
        }

        var again = await EnsureAsync(now.AddDays(1)).ConfigureAwait(true);

        Assert.Equal(QuotaPeriodRenewalOutcome.AlreadyOpen, again.Outcome);

        var after = await ReadAsync(opened.PeriodKey).ConfigureAwait(true);

        Assert.Equal(4, after.CompletedPages);
        Assert.Equal(496, after.AvailablePages);
    }

    [RequiresSqlServerFact]
    public async Task The_allowance_on_the_row_is_the_configured_one()
    {
        var now = QuotaTestMonth.Next();

        var renewal = await EnsureAsync(now, monthlyLimit: 120).ConfigureAwait(true);

        var period = await ReadAsync(renewal.PeriodKey).ConfigureAwait(true);

        Assert.Equal(120, period.LimitPages);
    }

    [RequiresSqlServerFact]
    public async Task Ten_callers_opening_one_month_write_one_row()
    {
        var now = QuotaTestMonth.Next();

        var renewals = await Task.WhenAll(
                Enumerable.Range(0, 10).Select(_ => Task.Run(() => EnsureAsync(now))))
            .ConfigureAwait(true);

        var periodKey = renewals[0].PeriodKey;

        Assert.All(renewals, renewal => Assert.Equal(periodKey, renewal.PeriodKey));

        Assert.Single(renewals, renewal => renewal.WasOpened);

        await using var context = _database.CreateContext();

        Assert.Equal(
            1,
            await context.AnalysisQuotaPeriods
                .CountAsync(period => period.PeriodKey == periodKey)
                .ConfigureAwait(true));
    }

    private async Task<QuotaPeriodRenewal> EnsureAsync(
        DateTimeOffset nowUtc,
        int monthlyLimit = 500)
    {
        await using var context = _database.CreateContext();

        return await CreateService(context, monthlyLimit)
            .EnsureCurrentPeriodAsync(nowUtc)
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

    private static SqlQuotaPeriodRenewalService CreateService(
        KvittonDbContext context,
        int monthlyLimit) =>
        new(
            context,
            new CalendarMonthQuotaPeriodCalculator(),
            Options.Create(new ReceiptAnalysisQuotaOptions { MonthlyPageLimit = monthlyLimit }),
            NullLogger<SqlQuotaPeriodRenewalService>.Instance);
}
