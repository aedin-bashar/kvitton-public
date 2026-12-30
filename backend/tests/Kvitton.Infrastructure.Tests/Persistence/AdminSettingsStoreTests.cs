using Kvitton.Application.Admin;
using Kvitton.Infrastructure.Persistence;
using Kvitton.Infrastructure.Quotas;
using Kvitton.Infrastructure.Tests.Database;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Kvitton.Infrastructure.Tests.Persistence;

[Collection(SqlServerCollection.Name)]
public class AdminSettingsStoreTests
{
    private static readonly DateTimeOffset Now = new(2026, 9, 17, 9, 30, 0, TimeSpan.Zero);

    private readonly SqlServerDatabase _database;

    public AdminSettingsStoreTests(SqlServerDatabase database) => _database = database;

    [RequiresSqlServerFact]
    public async Task With_no_rows_the_read_falls_back_to_signup_open_the_configured_default_and_no_banner()
    {
        await ClearAsync().ConfigureAwait(true);

        var settings = await ReadAsync(defaultUserMonthlyPages: 30).ConfigureAwait(true);

        Assert.True(settings.SignupOpen);
        Assert.Equal(30, settings.DefaultUserMonthlyPages);
        Assert.Equal(string.Empty, settings.MaintenanceBannerText);
    }

    [RequiresSqlServerFact]
    public async Task Staging_and_saving_writes_all_three_rows_and_the_read_answers_with_them()
    {
        await ClearAsync().ConfigureAwait(true);

        var admin = Guid.NewGuid();
        var settings = new AdminSettings(SignupOpen: false, DefaultUserMonthlyPages: 12, MaintenanceBannerText: "Underhåll pågår.");

        await StageAndSaveAsync(settings, admin).ConfigureAwait(true);

        var read = await ReadAsync().ConfigureAwait(true);

        Assert.False(read.SignupOpen);
        Assert.Equal(12, read.DefaultUserMonthlyPages);
        Assert.Equal("Underhåll pågår.", read.MaintenanceBannerText);

        await using var context = _database.CreateContext();

        var row = await context.AppSettings.SingleAsync(s => s.Key == "SignupOpen").ConfigureAwait(true);
        Assert.Equal(admin, row.UpdatedByUserId);
        Assert.Equal(Now, row.UpdatedAtUtc);
    }

    [RequiresSqlServerFact]
    public async Task Staging_twice_updates_the_same_three_rows_rather_than_adding_more()
    {
        await ClearAsync().ConfigureAwait(true);

        await StageAndSaveAsync(
                new AdminSettings(true, 25, "First banner."),
                Guid.NewGuid())
            .ConfigureAwait(true);

        await StageAndSaveAsync(
                new AdminSettings(false, 5, string.Empty),
                Guid.NewGuid())
            .ConfigureAwait(true);

        var read = await ReadAsync().ConfigureAwait(true);

        Assert.False(read.SignupOpen);
        Assert.Equal(5, read.DefaultUserMonthlyPages);
        Assert.Equal(string.Empty, read.MaintenanceBannerText);

        await using var context = _database.CreateContext();

        Assert.Equal(
            3,
            await context.AppSettings.CountAsync(row => KnownKeys.Contains(row.Key)).ConfigureAwait(true));
    }

    private static readonly string[] KnownKeys =
    [
        "SignupOpen",
        "DefaultUserMonthlyPages",
        "MaintenanceBannerText",
    ];

    private async Task ClearAsync()
    {
        await using var context = _database.CreateContext();

        var rows = await context.AppSettings
            .Where(row => KnownKeys.Contains(row.Key))
            .ToListAsync()
            .ConfigureAwait(true);

        context.AppSettings.RemoveRange(rows);

        await context.SaveChangesAsync().ConfigureAwait(true);
    }

    private async Task StageAndSaveAsync(AdminSettings settings, Guid updatedByUserId)
    {
        await using var context = _database.CreateContext();

        var store = new SqlAdminSettingsStore(context, Options.Create(new ReceiptAnalysisQuotaOptions()));

        await store.StageAsync(settings, updatedByUserId, Now).ConfigureAwait(true);
        await context.SaveChangesAsync().ConfigureAwait(true);
    }

    private async Task<AdminSettings> ReadAsync(int defaultUserMonthlyPages = 25)
    {
        await using var context = _database.CreateContext();

        var store = new SqlAdminSettingsStore(
            context,
            Options.Create(new ReceiptAnalysisQuotaOptions { DefaultUserMonthlyPages = defaultUserMonthlyPages }));

        return await store.ReadAsync().ConfigureAwait(true);
    }
}
