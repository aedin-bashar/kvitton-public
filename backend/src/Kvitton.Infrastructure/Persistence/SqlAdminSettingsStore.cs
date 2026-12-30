using System.Globalization;
using Kvitton.Application.Admin;
using Kvitton.Infrastructure.Persistence.Entities;
using Kvitton.Infrastructure.Quotas;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Kvitton.Infrastructure.Persistence;

public sealed class SqlAdminSettingsStore : IAdminSettingsStore
{
    internal const string SignupOpenKey = "SignupOpen";

    internal const string DefaultUserMonthlyPagesKey = "DefaultUserMonthlyPages";

    internal const string MaintenanceBannerTextKey = "MaintenanceBannerText";

    private static readonly string[] Keys =
    [
        SignupOpenKey,
        DefaultUserMonthlyPagesKey,
        MaintenanceBannerTextKey,
    ];

    private readonly KvittonDbContext _context;
    private readonly ReceiptAnalysisQuotaOptions _limits;

    public SqlAdminSettingsStore(KvittonDbContext context, IOptions<ReceiptAnalysisQuotaOptions> limits)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(limits);

        _context = context;
        _limits = limits.Value;
    }

    public async Task<AdminSettings> ReadAsync(CancellationToken cancellationToken = default)
    {
        var rows = await _context.AppSettings
            .AsNoTracking()
            .Where(row => Keys.Contains(row.Key))
            .ToDictionaryAsync(row => row.Key, row => row.Value, StringComparer.Ordinal, cancellationToken)
            .ConfigureAwait(false);

        var signupOpen = rows.TryGetValue(SignupOpenKey, out var signupOpenValue)
            && bool.TryParse(signupOpenValue, out var parsedSignupOpen)
            ? parsedSignupOpen
            : true;

        var defaultUserMonthlyPages = rows.TryGetValue(DefaultUserMonthlyPagesKey, out var defaultPagesValue)
            && int.TryParse(defaultPagesValue, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsedDefaultPages)
            ? parsedDefaultPages
            : _limits.DefaultUserMonthlyPages;

        var bannerText = rows.GetValueOrDefault(MaintenanceBannerTextKey, string.Empty);

        return new AdminSettings(signupOpen, defaultUserMonthlyPages, bannerText);
    }

    public async Task StageAsync(
        AdminSettings settings,
        Guid updatedByUserId,
        DateTimeOffset updatedAtUtc,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(settings);

        await StageOneAsync(
                SignupOpenKey,
                settings.SignupOpen.ToString(CultureInfo.InvariantCulture),
                updatedByUserId,
                updatedAtUtc,
                cancellationToken)
            .ConfigureAwait(false);

        await StageOneAsync(
                DefaultUserMonthlyPagesKey,
                settings.DefaultUserMonthlyPages.ToString(CultureInfo.InvariantCulture),
                updatedByUserId,
                updatedAtUtc,
                cancellationToken)
            .ConfigureAwait(false);

        await StageOneAsync(
                MaintenanceBannerTextKey,
                settings.MaintenanceBannerText,
                updatedByUserId,
                updatedAtUtc,
                cancellationToken)
            .ConfigureAwait(false);
    }

    private async Task StageOneAsync(
        string key,
        string value,
        Guid updatedByUserId,
        DateTimeOffset updatedAtUtc,
        CancellationToken cancellationToken)
    {
        var row = await _context.AppSettings
            .FindAsync([key], cancellationToken)
            .ConfigureAwait(false);

        if (row is null)
        {
            row = new AppSetting { Key = key };
            _context.AppSettings.Add(row);
        }

        row.Value = value;
        row.UpdatedAtUtc = updatedAtUtc;
        row.UpdatedByUserId = updatedByUserId;
    }
}
