using Kvitton.Domain.Budgets;
using Kvitton.Domain.Categories;
using Kvitton.Domain.Merchants;
using Kvitton.Domain.Quotas;
using Kvitton.Domain.Receipts;
using Kvitton.Domain.Warranties;
using Kvitton.Infrastructure.Identity;
using Kvitton.Infrastructure.Persistence.Converters;
using Kvitton.Infrastructure.Persistence.Entities;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace Kvitton.Infrastructure.Persistence;

public class KvittonDbContext : IdentityDbContext<ApplicationUser, ApplicationRole, Guid>
{
    public const string ConnectionStringName = "Kvitton";

    public KvittonDbContext(DbContextOptions<KvittonDbContext> options)
        : base(options)
    {
    }

    public DbSet<UserProfile> UserProfiles => Set<UserProfile>();

    public DbSet<SecurityEvent> SecurityEvents => Set<SecurityEvent>();

    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();

    public DbSet<AppSetting> AppSettings => Set<AppSetting>();

    public DbSet<Receipt> Receipts => Set<Receipt>();

    public DbSet<Merchant> Merchants => Set<Merchant>();

    public DbSet<Category> Categories => Set<Category>();

    public DbSet<CategoryRule> CategoryRules => Set<CategoryRule>();

    public DbSet<AnalysisQuotaPeriod> AnalysisQuotaPeriods => Set<AnalysisQuotaPeriod>();

    public DbSet<AnalysisQuotaReservation> AnalysisQuotaReservations => Set<AnalysisQuotaReservation>();

    public DbSet<UserQuotaUsage> UserQuotaUsages => Set<UserQuotaUsage>();

    public DbSet<Budget> Budgets => Set<Budget>();

    public DbSet<WarrantyTracking> WarrantyTrackings => Set<WarrantyTracking>();

    protected override void ConfigureConventions(ModelConfigurationBuilder builder)
    {
        base.ConfigureConventions(builder);

        builder.Properties<ReceiptId>()
            .HaveConversion<ReceiptIdConverter>();

        builder.Properties<MerchantId>()
            .HaveConversion<MerchantIdConverter>();

        builder.Properties<CategoryId>()
            .HaveConversion<CategoryIdConverter>();

        builder.Properties<BudgetId>()
            .HaveConversion<BudgetIdConverter>();

        builder.Properties<WarrantyTrackingId>()
            .HaveConversion<WarrantyTrackingIdConverter>();

        builder.Properties<CategoryRuleId>()
            .HaveConversion<CategoryRuleIdConverter>();

        builder.Properties<CountryCode>()
            .HaveConversion<CountryCodeConverter>();

        builder.Properties<FileHash>()
            .HaveConversion<FileHashConverter, FileHashComparer>()
            .HaveColumnType("binary(32)");
    }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.ApplyConfigurationsFromAssembly(typeof(KvittonDbContext).Assembly);
    }
}
