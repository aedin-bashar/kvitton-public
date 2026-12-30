using Kvitton.Application.Admin;
using Kvitton.Domain.Quotas;
using Kvitton.Domain.Receipts;
using Kvitton.Infrastructure.Identity;
using Kvitton.Infrastructure.Persistence;
using Kvitton.Infrastructure.Persistence.Entities;
using Kvitton.Infrastructure.Quotas;
using Kvitton.Infrastructure.Tests.Database;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Kvitton.Infrastructure.Tests.Persistence;

[Collection(SqlServerCollection.Name)]
public class AdminUserReadModelTests
{
    private static readonly DateTimeOffset Noon = new(2026, 9, 15, 12, 0, 0, TimeSpan.Zero);

    private const string PeriodKey = "2026-09";

    private readonly SqlServerDatabase _database;

    public AdminUserReadModelTests(SqlServerDatabase database) => _database = database;

    [RequiresSqlServerFact]
    public async Task It_filters_the_directory_by_an_email_substring()
    {
        var tag = Tag();
        await SeedUserAsync($"alpha-{tag}@kvitton.test", verified: true).ConfigureAwait(true);
        await SeedUserAsync($"beta-{tag}@kvitton.test", verified: true).ConfigureAwait(true);
        await SeedUserAsync($"gamma-other@kvitton.test", verified: true).ConfigureAwait(true);

        var page = await ListAsync(Criteria() with { Search = tag }).ConfigureAwait(true);

        Assert.Equal(2, page.TotalCount);
        Assert.All(page.Rows, row => Assert.Contains(tag, row.Email));
    }

    [RequiresSqlServerFact]
    public async Task It_filters_by_verified_and_by_lockout()
    {
        var tag = Tag();
        await SeedUserAsync($"v-{tag}@kvitton.test", verified: true).ConfigureAwait(true);
        await SeedUserAsync($"u-{tag}@kvitton.test", verified: false).ConfigureAwait(true);
        await SeedUserAsync($"l-{tag}@kvitton.test", verified: true, lockedUntil: Noon.AddHours(1)).ConfigureAwait(true);

        var verified = await ListAsync(Criteria() with { Search = tag, Verified = true }).ConfigureAwait(true);
        Assert.Equal(2, verified.TotalCount);

        var locked = await ListAsync(Criteria() with { Search = tag, LockedOut = true }).ConfigureAwait(true);
        var lockedRow = Assert.Single(locked.Rows);
        Assert.True(lockedRow.LockedOut);
        Assert.StartsWith($"l-{tag}", lockedRow.Email);

        var unlocked = await ListAsync(Criteria() with { Search = tag, LockedOut = false }).ConfigureAwait(true);
        Assert.Equal(2, unlocked.TotalCount);
    }

    [RequiresSqlServerFact]
    public async Task It_filters_by_role()
    {
        var tag = Tag();
        var admin = await SeedUserAsync($"admin-{tag}@kvitton.test", verified: true).ConfigureAwait(true);
        await SeedUserAsync($"plain-{tag}@kvitton.test", verified: true).ConfigureAwait(true);
        await GrantRoleAsync(admin, "Admin").ConfigureAwait(true);

        var admins = await ListAsync(Criteria() with { Search = tag, Role = "Admin" }).ConfigureAwait(true);

        var row = Assert.Single(admins.Rows);
        Assert.Equal(admin, row.UserId);
        Assert.Contains("Admin", row.Roles);
    }

    [RequiresSqlServerFact]
    public async Task It_sorts_by_pages_used_and_carries_the_effective_cap()
    {
        var tag = Tag();
        var light = await SeedUserAsync($"light-{tag}@kvitton.test", verified: true).ConfigureAwait(true);
        var heavy = await SeedUserAsync($"heavy-{tag}@kvitton.test", verified: true).ConfigureAwait(true);

        await SeedUsageAsync(light, PeriodKey, used: 2).ConfigureAwait(true);
        await SeedUsageAsync(heavy, PeriodKey, used: 9, capOverride: 40, bonus: 5).ConfigureAwait(true);

        var page = await ListAsync(
                Criteria() with { Search = tag, Sort = AdminUserSort.PagesUsedDescending })
            .ConfigureAwait(true);

        Assert.Equal(heavy, page.Rows[0].UserId);
        Assert.Equal(9, page.Rows[0].PagesUsed);
        Assert.Equal(45, page.Rows[0].EffectiveCap);
        Assert.Equal(2, page.Rows[1].PagesUsed);
    }

    [RequiresSqlServerFact]
    public async Task It_pages_the_directory()
    {
        var tag = Tag();
        for (var i = 0; i < 5; i++)
        {
            await SeedUserAsync($"p{i}-{tag}@kvitton.test", verified: true).ConfigureAwait(true);
        }

        var first = await ListAsync(Criteria() with { Search = tag, Skip = 0, Take = 2 }).ConfigureAwait(true);
        var third = await ListAsync(Criteria() with { Search = tag, Skip = 4, Take = 2 }).ConfigureAwait(true);

        Assert.Equal(5, first.TotalCount);
        Assert.Equal(2, first.Rows.Count);
        Assert.Single(third.Rows);
        Assert.DoesNotContain(third.Rows, row => first.Rows.Any(other => other.UserId == row.UserId));
    }

    [RequiresSqlServerFact]
    public async Task An_unknown_id_reads_as_null()
    {
        var detail = await FindAsync(Guid.NewGuid()).ConfigureAwait(true);

        Assert.Null(detail);
    }

    [RequiresSqlServerFact]
    public async Task The_detail_read_joins_the_profile_roles_quota_and_receipts()
    {
        var tag = Tag();
        var id = await SeedUserAsync($"detail-{tag}@kvitton.test", verified: true).ConfigureAwait(true);
        await SeedProfileAsync(id, "Detaljerad", "Malmö").ConfigureAwait(true);
        await GrantRoleAsync(id, "Admin").ConfigureAwait(true);
        await GrantRoleAsync(id, "User").ConfigureAwait(true);
        await SeedUsageAsync(id, PeriodKey, used: 4, capOverride: null, bonus: 3).ConfigureAwait(true);
        await SeedReceiptAsync(id, ReceiptStatus.Confirmed).ConfigureAwait(true);
        await SeedReceiptAsync(id, ReceiptStatus.Confirmed).ConfigureAwait(true);
        await SeedReceiptAsync(id, ReceiptStatus.NeedsReview).ConfigureAwait(true);

        var detail = await FindAsync(id).ConfigureAwait(true);

        Assert.NotNull(detail);
        Assert.Equal("Detaljerad", detail!.Profile!.DisplayName);
        Assert.Equal("Malmö", detail.Profile.HomeCity);
        Assert.Contains("Admin", detail.Roles);
        Assert.Contains("User", detail.Roles);

        Assert.Equal(PeriodKey, detail.Quota.PeriodKey);
        Assert.Equal(4, detail.Quota.PagesUsed);
        Assert.Equal(3, detail.Quota.BonusPages);
        Assert.Equal(28, detail.Quota.EffectiveCap);

        Assert.Equal(3, detail.ReceiptTotal);
        var confirmed = detail.ReceiptsByStatus.Single(row => row.Status == ReceiptStatus.Confirmed);
        Assert.Equal(2, confirmed.Count);
    }

    [RequiresSqlServerFact]
    public async Task An_account_with_no_profile_row_has_a_null_profile_and_the_default_cap()
    {
        var tag = Tag();
        var id = await SeedUserAsync($"noprofile-{tag}@kvitton.test", verified: true).ConfigureAwait(true);

        var detail = await FindAsync(id).ConfigureAwait(true);

        Assert.NotNull(detail);
        Assert.Null(detail!.Profile);
        Assert.Equal(25, detail.Quota.EffectiveCap);
        Assert.Equal(25, detail.Quota.PagesRemaining);
        Assert.Empty(detail.Roles);
    }

    [RequiresSqlServerFact]
    public async Task An_unknown_id_reads_as_null_from_the_quota_only_read_too()
    {
        var quota = await FindQuotaAsync(Guid.NewGuid()).ConfigureAwait(true);

        Assert.Null(quota);
    }

    [RequiresSqlServerFact]
    public async Task An_account_with_no_usage_row_reads_the_default_cap_from_the_quota_only_read()
    {
        var tag = Tag();
        var id = await SeedUserAsync($"quotaonly-{tag}@kvitton.test", verified: true).ConfigureAwait(true);

        var quota = await FindQuotaAsync(id).ConfigureAwait(true);

        Assert.NotNull(quota);
        Assert.Equal(PeriodKey, quota!.PeriodKey);
        Assert.Null(quota.CapOverride);
        Assert.Equal(0, quota.BonusPages);
        Assert.Equal(25, quota.EffectiveCap);
        Assert.Equal(25, quota.PagesRemaining);
    }

    [RequiresSqlServerFact]
    public async Task An_account_with_an_override_and_a_bonus_reads_the_effective_cap_from_the_quota_only_read()
    {
        var tag = Tag();
        var id = await SeedUserAsync($"quotawith-{tag}@kvitton.test", verified: true).ConfigureAwait(true);
        await SeedUsageAsync(id, PeriodKey, used: 4, capOverride: 40, bonus: 5).ConfigureAwait(true);

        var quota = await FindQuotaAsync(id).ConfigureAwait(true);

        Assert.NotNull(quota);
        Assert.Equal(40, quota!.CapOverride);
        Assert.Equal(5, quota.BonusPages);
        Assert.Equal(4, quota.PagesUsed);
        Assert.Equal(45, quota.EffectiveCap);
        Assert.Equal(41, quota.PagesRemaining);
    }

    private async Task<AdminUserQuota?> FindQuotaAsync(Guid userId)
    {
        await using var context = _database.CreateContext();

        return await new SqlAdminUserReadModel(context, Options.Create(new ReceiptAnalysisQuotaOptions()))
            .FindQuotaAsync(userId, PeriodKey)
            .ConfigureAwait(true);
    }

    private static string Tag() => Guid.NewGuid().ToString("N")[..12];

    private static AdminUserListCriteria Criteria() => new(
        Search: null,
        Verified: null,
        LockedOut: null,
        Role: null,
        Sort: AdminUserSort.EmailAscending,
        PeriodKey: PeriodKey,
        NowUtc: Noon,
        Skip: 0,
        Take: 50);

    private async Task<AdminUserPage> ListAsync(AdminUserListCriteria criteria)
    {
        await using var context = _database.CreateContext();

        return await new SqlAdminUserReadModel(context, Options.Create(new ReceiptAnalysisQuotaOptions()))
            .ListAsync(criteria)
            .ConfigureAwait(true);
    }

    private async Task<AdminUserDetail?> FindAsync(Guid userId)
    {
        await using var context = _database.CreateContext();

        return await new SqlAdminUserReadModel(context, Options.Create(new ReceiptAnalysisQuotaOptions()))
            .FindAsync(userId, PeriodKey, Noon)
            .ConfigureAwait(true);
    }

    private async Task<Guid> SeedUserAsync(string email, bool verified, DateTimeOffset? lockedUntil = null)
    {
        var id = Guid.NewGuid();

        await using var context = _database.CreateContext();

        context.Users.Add(new ApplicationUser(email)
        {
            Id = id,
            Email = email,
            NormalizedUserName = email.ToUpperInvariant(),
            NormalizedEmail = email.ToUpperInvariant(),
            EmailConfirmed = verified,
            LockoutEnd = lockedUntil,
            SecurityStamp = Guid.NewGuid().ToString("N"),
        });

        await context.SaveChangesAsync().ConfigureAwait(true);

        return id;
    }

    private async Task SeedProfileAsync(Guid userId, string displayName, string? homeCity)
    {
        await using var context = _database.CreateContext();

        context.UserProfiles.Add(new UserProfile
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            DisplayName = displayName,
            LanguageCode = "sv",
            CurrencyCode = "SEK",
            HomeCity = homeCity,
            CreatedAtUtc = Noon.AddMonths(-2),
            UpdatedAtUtc = Noon.AddDays(-1),
        });

        await context.SaveChangesAsync().ConfigureAwait(true);
    }

    private async Task GrantRoleAsync(Guid userId, string roleName)
    {
        await using var context = _database.CreateContext();

        var role = await context.Roles
            .FirstOrDefaultAsync(candidate => candidate.Name == roleName)
            .ConfigureAwait(true);

        if (role is null)
        {
            role = new ApplicationRole
            {
                Id = Guid.NewGuid(),
                Name = roleName,
                NormalizedName = roleName.ToUpperInvariant(),
            };

            context.Roles.Add(role);
            await context.SaveChangesAsync().ConfigureAwait(true);
        }

        context.UserRoles.Add(new IdentityUserRole<Guid> { UserId = userId, RoleId = role.Id });

        await context.SaveChangesAsync().ConfigureAwait(true);
    }

    private async Task SeedUsageAsync(
        Guid userId,
        string periodKey,
        int used,
        int? capOverride = null,
        int bonus = 0)
    {
        var usage = UserQuotaUsage.Open(Guid.NewGuid(), userId, periodKey, Noon);

        if (capOverride is { } cap)
        {
            usage.OverrideCap(cap, Noon);
        }

        if (bonus > 0)
        {
            usage.GrantBonusPages(bonus, Noon);
        }

        if (used > 0)
        {
            usage.TryReserve(used, 500, Noon);
            usage.CompleteReservation(used, Noon);
        }

        await using var context = _database.CreateContext();
        context.UserQuotaUsages.Add(usage);
        await context.SaveChangesAsync().ConfigureAwait(true);
    }

    private async Task SeedReceiptAsync(Guid userId, ReceiptStatus status)
    {
        var receipt = Receipt.Upload(ReceiptId.New(), userId, Noon);

        receipt.Queue(Noon.AddSeconds(1));
        receipt.BeginProcessing(Noon.AddSeconds(2));
        receipt.RecordExtraction(
            new ReceiptReading
            {
                Merchant = ExtractedField<MerchantName>.Extracted(
                    MerchantName.From("ICA Maxi"), 0.97m, "ICA Maxi"),
                TransactionDate = ExtractedField<DateOnly>.Extracted(new DateOnly(2026, 9, 10), 0.98m),
            },
            Noon.AddSeconds(3));

        if (status is not ReceiptStatus.Processing)
        {
            receipt.CompleteExtraction(Noon.AddSeconds(4));
        }

        if (status is ReceiptStatus.Confirmed)
        {
            receipt.Confirm(Noon.AddSeconds(5));
        }

        await using var context = _database.CreateContext();
        context.Receipts.Add(receipt);
        await context.SaveChangesAsync().ConfigureAwait(true);
    }
}
