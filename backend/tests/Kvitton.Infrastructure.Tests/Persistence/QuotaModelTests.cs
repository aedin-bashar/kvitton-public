using Kvitton.Domain.Quotas;
using Kvitton.Domain.Receipts;
using Kvitton.Infrastructure.Identity;
using Kvitton.Infrastructure.Persistence;
using Kvitton.Infrastructure.Persistence.Configurations;
using Kvitton.Infrastructure.Persistence.Converters;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Kvitton.Infrastructure.Tests.Persistence;

public class QuotaModelTests
{
    private static KvittonDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<KvittonDbContext>()
            .UseSqlServer()
            .Options;

        return new KvittonDbContext(options);
    }

    private static IEntityType Entity<T>()
    {
        using var context = CreateContext();

        return context.Model.FindEntityType(typeof(T))!;
    }

    [Fact]
    public void The_quota_tables_are_mapped_under_the_names_the_spec_lists()
    {
        Assert.Equal("AnalysisQuotaPeriods", Entity<AnalysisQuotaPeriod>().GetTableName());
        Assert.Equal("AnalysisQuotaReservations", Entity<AnalysisQuotaReservation>().GetTableName());
        Assert.Equal("UserQuotaUsages", Entity<UserQuotaUsage>().GetTableName());
    }

    [Fact]
    public void Every_quota_id_is_the_one_the_domain_minted()
    {
        Assert.Equal(ValueGenerated.Never, KeyOf<AnalysisQuotaPeriod>());
        Assert.Equal(ValueGenerated.Never, KeyOf<AnalysisQuotaReservation>());
        Assert.Equal(ValueGenerated.Never, KeyOf<UserQuotaUsage>());

        static ValueGenerated KeyOf<T>() =>
            Entity<T>().FindProperty("Id")!.ValueGenerated;
    }

    [Fact]
    public void The_month_is_a_char_7_in_all_three_tables()
    {
        foreach (var property in new[]
        {
            Entity<AnalysisQuotaPeriod>().FindProperty(nameof(AnalysisQuotaPeriod.PeriodKey))!,
            Entity<AnalysisQuotaReservation>().FindProperty(nameof(AnalysisQuotaReservation.PeriodKey))!,
            Entity<UserQuotaUsage>().FindProperty(nameof(UserQuotaUsage.PeriodKey))!,
        })
        {
            Assert.Equal("char(7)", property.GetColumnType());
            Assert.Equal(QuotaPeriodKey.Length, property.GetMaxLength());
            Assert.False(property.IsNullable);
            Assert.False(property.IsUnicode());
        }
    }

    [Fact]
    public void A_month_can_only_have_one_period()
    {
        var index = Assert.Single(Entity<AnalysisQuotaPeriod>().GetIndexes());

        Assert.Equal(nameof(AnalysisQuotaPeriod.PeriodKey), Assert.Single(index.Properties).Name);
        Assert.True(index.IsUnique);
    }

    [Fact]
    public void A_user_can_only_have_one_usage_row_per_month()
    {
        var index = Assert.Single(Entity<UserQuotaUsage>().GetIndexes());

        Assert.Equal(
            [nameof(UserQuotaUsage.UserId), nameof(UserQuotaUsage.PeriodKey)],
            index.Properties.Select(property => property.Name));
        Assert.True(index.IsUnique);
    }

    [Fact]
    public void Both_counter_tables_carry_the_rowversion_spec_10_2_compares()
    {
        foreach (var rowVersion in new[]
        {
            Entity<AnalysisQuotaPeriod>().FindProperty(AnalysisQuotaPeriodConfiguration.RowVersionProperty)!,
            Entity<UserQuotaUsage>().FindProperty(UserQuotaUsageConfiguration.RowVersionProperty)!,
        })
        {
            Assert.Equal("rowversion", rowVersion.GetColumnType());
            Assert.True(rowVersion.IsConcurrencyToken);
        }
    }

    [Fact]
    public void The_reservation_status_is_a_tinyint_and_its_receipt_id_the_domains_own_type()
    {
        var reservation = Entity<AnalysisQuotaReservation>();

        Assert.Equal(
            "tinyint",
            reservation.FindProperty(nameof(AnalysisQuotaReservation.Status))!.GetColumnType());

        var receiptId = reservation.FindProperty(nameof(AnalysisQuotaReservation.ReceiptId))!;
        Assert.IsType<ReceiptIdConverter>(receiptId.GetValueConverter());
        Assert.False(receiptId.IsNullable);
    }

    [Fact]
    public void A_user_with_no_override_is_a_null_and_not_a_zero()
    {
        var usage = Entity<UserQuotaUsage>();

        Assert.True(usage.FindProperty(nameof(UserQuotaUsage.CapOverride))!.IsNullable);

        var bonus = usage.FindProperty(nameof(UserQuotaUsage.BonusPages))!;
        Assert.False(bonus.IsNullable);
        Assert.Equal(0, bonus.GetDefaultValue());
    }

    [Fact]
    public void A_reservation_is_looked_up_by_its_receipt_and_by_what_is_outstanding_in_a_month()
    {
        var indexes = Entity<AnalysisQuotaReservation>().GetIndexes()
            .Select(index => string.Join(", ", index.Properties.Select(property => property.Name)))
            .OrderBy(columns => columns, StringComparer.Ordinal)
            .ToArray();

        Assert.Equal(["PeriodKey, Status", "ReceiptId", "UserId"], indexes);

        Assert.False(Assert.Single(
            Entity<AnalysisQuotaReservation>().GetIndexes(),
            index => index.Properties.Count == 1
                && index.Properties[0].Name == nameof(AnalysisQuotaReservation.ReceiptId)).IsUnique);
    }

    [Fact]
    public void Deleting_a_receipt_takes_its_reservations_and_the_user_key_does_not_cascade()
    {
        var foreignKeys = Entity<AnalysisQuotaReservation>()
            .GetForeignKeys()
            .ToDictionary(fk => Assert.Single(fk.Properties).Name, fk => fk.DeleteBehavior);

        Assert.Equal(
            new Dictionary<string, DeleteBehavior>
            {
                [nameof(AnalysisQuotaReservation.ReceiptId)] = DeleteBehavior.Cascade,
                [nameof(AnalysisQuotaReservation.UserId)] = DeleteBehavior.NoAction,
            },
            foreignKeys);

        Assert.Equal(
            DeleteBehavior.Cascade,
            Assert.Single(Entity<UserQuotaUsage>().GetForeignKeys()).DeleteBehavior);
    }

    [Fact]
    public void The_period_a_reservation_names_is_a_value_and_not_a_foreign_key()
    {
        Assert.All(
            Entity<AnalysisQuotaReservation>().GetForeignKeys(),
            fk => Assert.NotEqual(typeof(AnalysisQuotaPeriod), fk.PrincipalEntityType.ClrType));

        Assert.Empty(Entity<AnalysisQuotaPeriod>().GetForeignKeys());
    }

    [Fact]
    public void Nothing_can_be_loaded_through_a_quota_row()
    {
        Assert.Empty(Entity<AnalysisQuotaPeriod>().GetNavigations());
        Assert.Empty(Entity<AnalysisQuotaReservation>().GetNavigations());
        Assert.Empty(Entity<UserQuotaUsage>().GetNavigations());
    }

    [Fact]
    public void Reading_the_quota_tables_touches_no_image_bytes()
    {
        using var context = CreateContext();

        BlobColumns.AreNotSelectedBy(context.AnalysisQuotaPeriods);
        BlobColumns.AreNotSelectedBy(context.AnalysisQuotaReservations);
        BlobColumns.AreNotSelectedBy(context.UserQuotaUsages);
    }

    [Fact]
    public void The_three_tables_are_published_on_the_context()
    {
        var published = typeof(KvittonDbContext).GetProperties()
            .Select(property => property.PropertyType)
            .Where(type => type.IsGenericType && type.GetGenericTypeDefinition() == typeof(DbSet<>))
            .Select(type => type.GetGenericArguments()[0])
            .ToArray();

        Assert.Contains(typeof(AnalysisQuotaPeriod), published);
        Assert.Contains(typeof(AnalysisQuotaReservation), published);
        Assert.Contains(typeof(UserQuotaUsage), published);
    }

    [Fact]
    public void A_reservation_row_does_not_reach_for_the_user_through_the_receipt()
    {
        using var context = CreateContext();

        var sql = context.AnalysisQuotaReservations
            .Where(reservation => reservation.PeriodKey == "2026-07")
            .GroupBy(reservation => reservation.UserId)
            .Select(user => new { UserId = user.Key, Pages = user.Sum(r => r.PageCount) })
            .ToQueryString();

        Assert.DoesNotContain("[Receipts]", sql, StringComparison.Ordinal);
    }
}
